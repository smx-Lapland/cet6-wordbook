using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Data.Pdf;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Streams;

internal sealed class EntryLink {
    internal int Page, TargetPage;
    internal float Left, Bottom, Right, Top, TargetTop;
    internal string Word;
    internal bool Contains(float x, float y) { return x >= Left && x <= Right && y >= Bottom && y <= Top; }
}
internal sealed class Book : IDisposable {
    internal const float PageWidth=595.2756f, PageHeight=841.8898f;
    internal const string FileName="大学英语六级英汉词汇表（离线点读版）.pdf";
    readonly Dictionary<string,int[]> clips=new Dictionary<string,int[]>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<int,List<EntryLink>> links=new Dictionary<int,List<EntryLink>>();
    readonly List<EntryLink> names=new List<EntryLink>();
    FileStream file;
    PdfDocument pdf;
    GCHandle playing;
    readonly object audioLock=new object();
    readonly Dictionary<string,byte[]> cache=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
    readonly Queue<string> cacheOrder=new Queue<string>();
    int request;
    bool disposed;

    internal int Pages {get {return (int)pdf.PageCount;}}
    [DllImport("winmm.dll", EntryPoint="PlaySoundW")]
    static extern bool PlaySound(IntPtr wave,IntPtr module,uint flags);
    static async Task<T> Complete<T>(IAsyncOperation<T> op) {
        try {
            while(op.Status==AsyncStatus.Started) await Task.Delay(10);
            return op.GetResults();
        } finally {op.Close();}
    }
    static float Number(string value) {return float.Parse(value,CultureInfo.InvariantCulture);}
    internal async Task Open(string path) {
        if(!File.Exists(path)) throw new FileNotFoundException("请把「"+FileName+"」和点读器放在同一个文件夹里。");
        file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Library"),Encoding.UTF8)) {
            string line;
            while((line=reader.ReadLine())!=null) {
                var s=line.Split('\t');
                if(s[0]=="H") {
                    if(file.Length!=long.Parse(s[1],CultureInfo.InvariantCulture))
                        throw new InvalidDataException("词表版本不匹配，请打开点读器配套的离线点读版 PDF。");
                } else if(s[0]=="F") {
                    clips.Add(s[1],s.Skip(2).Select(v=>int.Parse(v,CultureInfo.InvariantCulture)).ToArray());
                } else {
                    var link=new EntryLink{Page=int.Parse(s[1]),Left=Number(s[2]),Bottom=Number(s[3]),Right=Number(s[4]),Top=Number(s[5])};
                    if(s[0]=="L") {link.Word=s[6];names.Add(link);}
                    else {link.TargetPage=int.Parse(s[6]);link.TargetTop=Number(s[7]);}
                    if(!links.ContainsKey(link.Page)) links[link.Page]=new List<EntryLink>();
                    links[link.Page].Add(link);
                }
            }
        }
        var source=await Complete(StorageFile.GetFileFromPathAsync(path));
        pdf=await Complete(PdfDocument.LoadFromFileAsync(source));
    }
    internal EntryLink Hit(int page,float x,float y) {
        List<EntryLink> found;
        return links.TryGetValue(page,out found)?found.FirstOrDefault(l=>l.Contains(x,y)):null;
    }
    internal EntryLink Search(string term) {
        var query=term.Trim();
        if(query.Length==0)return null;
        return names.FirstOrDefault(l=>string.Equals(l.Word,query,StringComparison.OrdinalIgnoreCase))
            ?? names.FirstOrDefault(l=>l.Word.StartsWith(query,StringComparison.OrdinalIgnoreCase));
    }
    internal async Task<Bitmap> Render(int pageNumber,int width) {
        using(var page=pdf.GetPage((uint)pageNumber))
        using(var stream=new InMemoryRandomAccessStream()) {
            var render=page.RenderToStreamAsync(stream,new PdfPageRenderOptions{DestinationWidth=(uint)width});
            try {while(render.Status==AsyncStatus.Started) await Task.Delay(10);render.GetResults();}
            finally {render.Close();}
            stream.Seek(0);
            using(var reader=new DataReader(stream.GetInputStreamAt(0))) {
                uint size=await Complete(reader.LoadAsync((uint)stream.Size));
                var bytes=new byte[(int)size];
                reader.ReadBytes(bytes);
                using(var memory=new MemoryStream(bytes))
                using(var image=Image.FromStream(memory)) return new Bitmap(image);
            }
        }
    }
    byte[] Decode(int[] c) {
        file.Position=c[0];
        byte[] packed;
        using(var reader=new BinaryReader(file,Encoding.UTF8,true)) packed=reader.ReadBytes(c[1]);
        if(packed.Length!=c[1]) throw new EndOfStreamException("音频数据不完整。");
        var pcm=new byte[c[2]];
        using(var block=new MemoryStream(packed,2,packed.Length-6,false))
        using(var inflate=new DeflateStream(block,CompressionMode.Decompress)) {
            int count=0;
            while(count<pcm.Length) {
                int n=inflate.Read(pcm,count,pcm.Length-count);
                if(n==0)throw new InvalidDataException("音频解码失败。");
                count+=n;
            }
        }
        for(int i=0;i<pcm.Length;i+=2) {byte first=pcm[i];pcm[i]=pcm[i+1];pcm[i+1]=first;}
        byte[] wave;
        using(var memory=new MemoryStream()) using(var w=new BinaryWriter(memory)) {
            w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+pcm.Length);
            w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);
            w.Write((short)1);w.Write(c[3]);w.Write(c[3]*2);w.Write((short)2);w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data"));w.Write(pcm.Length);w.Write(pcm);
            wave=memory.ToArray();
        }
        return wave;
    }
    internal async Task<int> PlayAsync(string word) {
        int ticket=Interlocked.Increment(ref request);
        try {
            int duration=await Task.Run(delegate {
                lock(audioLock) {
                    if(disposed || ticket!=Volatile.Read(ref request))return 0;
                    var clip=clips[word];
                    byte[] wave;
                    if(!cache.TryGetValue(word,out wave)) {
                        wave=Decode(clip);
                        if(cache.Count>=32)cache.Remove(cacheOrder.Dequeue());
                        cache.Add(word,wave);cacheOrder.Enqueue(word);
                    }
                    if(ticket!=Volatile.Read(ref request))return 0;
                    var next=GCHandle.Alloc(wave,GCHandleType.Pinned);
                    // PlaySound replaces the preceding clip. Keep both buffers pinned across the switch.
                    if(!PlaySound(next.AddrOfPinnedObject(),IntPtr.Zero,7)) {
                        next.Free();throw new IOException("Windows 未能播放声音，请检查音频输出设备。");
                    }
                    if(playing.IsAllocated)playing.Free();
                    playing=next;
                    return (int)(clip[2]*500L/clip[3]);
                }
            });
            return ticket==Volatile.Read(ref request)?duration:0;
        } catch {
            if(ticket!=Volatile.Read(ref request))return 0;
            throw;
        }
    }
    internal void Stop() {
        Interlocked.Increment(ref request);
        lock(audioLock) {
            if(playing.IsAllocated) {PlaySound(IntPtr.Zero,IntPtr.Zero,0);playing.Free();}
        }
    }
    public void Dispose() {
        Stop();
        lock(audioLock) {disposed=true;if(file!=null)file.Dispose();cache.Clear();cacheOrder.Clear();}
    }
}
