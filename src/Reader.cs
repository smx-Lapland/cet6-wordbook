using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class Reader : Form, IMessageFilter {
    const string Guide="点击单词或音标听英音，再点一次可重听。";
    readonly ReadingSurface surface=new ReadingSurface();
    readonly Book book=new Book();
    readonly ToolStrip toolbar=new ToolStrip{Dock=DockStyle.Top,GripStyle=ToolStripGripStyle.Hidden,Padding=new Padding(10,6,10,6),BackColor=Color.White};
    readonly ToolStripTextBox term=new ToolStripTextBox{AutoSize=false,Width=162,ToolTipText="输入英文单词，按回车查找并播放"};
    readonly ToolStripButton lookup=new ToolStripButton("查找");
    readonly StatusStrip footer=new StatusStrip{Dock=DockStyle.Bottom,SizingGrip=false,BackColor=Color.White,Padding=new Padding(10,4,12,4)};
    readonly ToolStripStatusLabel message=new ToolStripStatusLabel{Spring=true,TextAlign=ContentAlignment.MiddleLeft};
    readonly ToolStripStatusLabel position=new ToolStripStatusLabel();
    readonly Timer reset=new Timer();
    readonly string pdfPath,testLog;
    bool loaded;
    string lastSpoken;
    internal static int ExitCode;
    internal Reader(string path,string log) {
        testLog=log;pdfPath=path;
        Text="六级离线点读器";Font=new Font("Microsoft YaHei UI",10f);
        AutoScaleMode=AutoScaleMode.None;StartPosition=FormStartPosition.CenterScreen;
        var screen=Screen.PrimaryScreen.WorkingArea;
        Size=new Size(Math.Min(940,screen.Width-24),Math.Min(900,screen.Height-36));
        MinimumSize=new Size(Math.Min(420,screen.Width),Math.Min(320,screen.Height));
        if(testLog!=null){Opacity=0;ShowInTaskbar=false;}
        toolbar.Font=Font;term.Font=Font;footer.Font=Font;
        toolbar.Items.Add(new ToolStripLabel("查单词"));toolbar.Items.Add(term);toolbar.Items.Add(lookup);
        toolbar.Items.Add(new ToolStripSeparator());
        toolbar.Items.Add("两天背词",null,delegate{OpenPractice();});
        toolbar.Enabled=false;lookup.ToolTipText="找到词条并播放英音";
        footer.Items.Add(message);footer.Items.Add(position);
        message.ForeColor=Color.FromArgb(31,94,85);message.Text="正在打开离线词表…";
        Controls.Add(surface);Controls.Add(footer);Controls.Add(toolbar);
        lookup.Click+=delegate{Search();};
        term.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;Search();}};
        reset.Tick+=delegate{reset.Stop();message.Text=Guide;};
        surface.PositionChanged+=delegate{position.Text=String.Format("第 {0} / {1} 页",surface.FirstPage+1,book.Pages);};
        surface.LinkClicked+=link=>{if(link.Word==null)surface.Reveal(link.TargetPage,link.TargetTop);else Speak(link.Word);};
        Shown+=async delegate{await Start();};
        FormClosed+=delegate{Application.RemoveMessageFilter(this);reset.Stop();book.Dispose();};
    }
    async Task Start() {
        try {
            await book.Open(pdfPath);
            if(IsDisposed)return;
            surface.Attach(book);toolbar.Enabled=loaded=true;
            message.Text=Guide;surface.Focus();Application.AddMessageFilter(this);
            if(Array.IndexOf(Environment.GetCommandLineArgs(),"--practice")>=0) BeginInvoke((Action)OpenPractice);
            if(testLog!=null) {
                var report=await ReaderCheck.Run(surface,book,term,Search,()=>lastSpoken,testLog);
                File.WriteAllText(testLog,report,Encoding.UTF8);Close();
            }
        } catch(Exception e) {
            if(IsDisposed)return;
            message.Text=e.Message;
            if(testLog!=null){File.WriteAllText(testLog,e.ToString(),Encoding.UTF8);ExitCode=1;Close();}
        }
    }
    void OpenPractice() {
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"六级背词进度.txt");
        using(var practice=new Practice(path,w=>book.PlayAsync(w))) practice.ShowDialog(this);
        book.Stop();
    }
    void Search() {
        if(!loaded)return;
        var hit=book.Search(term.Text);
        if(hit==null){reset.Stop();message.Text=term.Text.Trim().Length==0?"请输入英文单词。":"词表中没有找到这个拼写。";return;}
        surface.Reveal(hit.Page,hit.Top+70);Speak(hit.Word);surface.Focus();
    }
    async void Speak(string word) {
        try {
            int duration=await book.PlayAsync(word);
            if(duration==0 || IsDisposed)return;
            lastSpoken=word;message.Text="正在播放英音  ·  "+word;
            reset.Stop();reset.Interval=Math.Max(800,duration+120);reset.Start();
        } catch(Exception e) {lastSpoken=null;reset.Stop();message.Text=e.Message;}
    }
    public bool PreFilterMessage(ref Message m) {
        if(m.Msg!=0x020A||!loaded||!ContainsFocus)return false;
        long packed=m.LParam.ToInt64();
        var screen=new Point(unchecked((short)packed),unchecked((short)(packed>>16)));
        if(!surface.ClientRectangle.Contains(surface.PointToClient(screen)))return false;
        surface.ScrollWheel(unchecked((short)(m.WParam.ToInt64()>>16)));return true;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys key) {
        if(loaded && key==(Keys.Control|Keys.F)){term.Focus();term.SelectAll();return true;}
        if(loaded && !term.Focused && surface.ScrollKey(key))return true;
        return base.ProcessCmdKey(ref msg,key);
    }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args) {
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        bool verify=args.Length==3&&args[0]=="--verify";
        string path=verify?Path.GetFullPath(args[1]):Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Book.FileName);
        Application.Run(new Reader(path,verify?args[2]:null));Environment.Exit(ExitCode);
    }
}
