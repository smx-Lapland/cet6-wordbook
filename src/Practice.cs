using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class PracticeCard {
    internal int Day;
    internal string Id, Word, Meaning, Example, Translation, Phonetic;
    public override string ToString() {return Word;}
}
sealed class WordList : ListBox {
    internal event Action Repeat;
    protected override void WndProc(ref Message m) {
        bool repeat=false;
        if(m.Msg==0x0201 || m.Msg==0x0203) {
            int xy=m.LParam.ToInt32();
            int index=IndexFromPoint((short)xy,(short)(xy>>16));
            repeat=index>=0 && index==SelectedIndex;
        }
        base.WndProc(ref m);
        if(repeat && Repeat!=null)Repeat();
    }
}
sealed class Practice : Form {
    readonly string progressPath;
    readonly Func<string,Task> play;
    readonly List<PracticeCard> cards=new List<PracticeCard>();
    HashSet<string> mastered=new HashSet<string>();
    readonly ComboBox day=new ComboBox(),mode=new ComboBox();
    readonly WordList list=new WordList {Dock=DockStyle.Fill,IntegralHeight=false,BorderStyle=BorderStyle.FixedSingle};
    readonly Label word=new Label(),meaning=new Label(),counts=new Label(),status=new Label();
    readonly Label phonetic=new Label(),example=new Label(),translation=new Label();
    bool detailsVisible=true;
    bool rebuilding;
    PracticeCard displayed;
    readonly Button reveal=new Button(),sound=new Button(),next=new Button(),change=new Button();
    PracticeCard Current {get{return list.SelectedItem as PracticeCard;}}
    bool Reviewing {get{return mode.SelectedIndex==1;}}
    internal Practice(string path,Func<string,Task> speak) {
        progressPath=path;play=speak;
        using(var input=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("PracticeCards"),Encoding.UTF8)) {
            string line;
            while((line=input.ReadLine())!=null) {
                var col=line.Split('\t');
                cards.Add(new PracticeCard{Day=int.Parse(col[0]),Id=col[0]+"-"+col[1],Word=col[2],Meaning=col[3],Example=col[4],Translation=col[5],Phonetic=col[6]});
            }
        }
        Text="两天背词";Font=new Font("Microsoft YaHei UI",10f);StartPosition=FormStartPosition.CenterParent;
        MinimumSize=new Size(540,370);Size=new Size(740,490);
        BackColor=Color.White;
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),ColumnCount=2,RowCount=4};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,31));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,69));
        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));grid.RowStyles.Add(new RowStyle(SizeType.Percent,53));grid.RowStyles.Add(new RowStyle(SizeType.Percent,47));grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var header=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true};
        foreach(var box in new[]{day,mode}) {box.DropDownStyle=ComboBoxStyle.DropDownList;box.Width=108;header.Controls.Add(box);}
        day.Items.AddRange(new object[]{"全部","第 1 天","第 2 天"});mode.Items.AddRange(new object[]{"待背","已背熟"});
        day.SelectedIndex=mode.SelectedIndex=0;counts.AutoSize=true;counts.Margin=new Padding(10,7,0,4);header.Controls.Add(counts);
        grid.Controls.Add(header,0,0);grid.SetColumnSpan(header,2);grid.Controls.Add(list,0,1);grid.SetRowSpan(list,2);
        var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Padding=new Padding(10)};
        var details=new TableLayoutPanel{ColumnCount=1,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top};
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach(var label in new[]{word,phonetic,meaning,example,translation}) {
            label.AutoSize=true;label.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right;
            label.Margin=new Padding(4,8,4,4);
            details.Controls.Add(label);
        }
        word.Font=new Font("Segoe UI",21f,FontStyle.Bold);word.ForeColor=Color.FromArgb(27,92,84);
        phonetic.Font=new Font("Segoe UI",14f);phonetic.ForeColor=Color.FromArgb(38,88,82);
        example.Font=new Font("Segoe UI",12f);translation.ForeColor=Color.FromArgb(54,74,77);
        scroll.Controls.Add(details);grid.Controls.Add(scroll,1,1);grid.SetRowSpan(scroll,2);
        var footer=new TableLayoutPanel{ColumnCount=1,RowCount=2,AutoSize=true,Dock=DockStyle.Fill};
        var actions=new FlowLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,WrapContents=true};
        foreach(var button in new[]{reveal,sound,next,change}){button.AutoSize=true;button.Padding=new Padding(5,3,5,3);actions.Controls.Add(button);}
        reveal.Text="看释义";sound.Text="听英音";next.Text="下一个";change.Text="已背熟，移出";
        status.AutoSize=true;status.ForeColor=Color.FromArgb(38,88,82);status.Padding=new Padding(3,4,2,2);
        footer.Controls.Add(actions,0,0);footer.Controls.Add(status,0,1);grid.Controls.Add(footer,0,3);grid.SetColumnSpan(footer,2);Controls.Add(grid);
        list.SelectedIndexChanged+=delegate{
            if(!rebuilding && Current!=displayed){Display();PlayCurrent();}
        };
        list.Repeat+=PlayCurrent;
        day.SelectedIndexChanged+=delegate{status.Text="";LoadProgress(null,0);};
        mode.SelectedIndexChanged+=delegate{status.Text="";LoadProgress(null,0);};
        Activated+=delegate{LoadProgress(Current==null?null:Current.Id,Math.Max(0,list.SelectedIndex),true);};
        reveal.Click+=delegate{detailsVisible=!detailsVisible;Display();};
        sound.Click+=delegate{PlayCurrent();};
        next.Click+=delegate{if(list.Items.Count>0)list.SelectedIndex=(list.SelectedIndex+1)%list.Items.Count;};
        change.Click+=delegate{ChangeCurrent();};
        LoadProgress(null,0);
    }
    HashSet<string> ReadProgress() {
        try {return new HashSet<string>(File.ReadAllLines(progressPath,Encoding.UTF8));}
        catch(FileNotFoundException) {return new HashSet<string>();}
    }
    void LoadProgress(string id,int index,bool onlyIfChanged=false) {
        try {
            var saved=ReadProgress();
            if(onlyIfChanged && mastered.SetEquals(saved))return;
            mastered=saved;RefreshList(id,index);
        }
        catch(Exception e){status.Text="读取进度失败："+e.Message;change.Enabled=false;}
    }
    void RefreshList(string id,int index) {
        var previousCard=displayed;
        var all=day.SelectedIndex==0?cards:cards.Where(c=>c.Day==day.SelectedIndex).ToList();
        var visible=all.Where(c=>mastered.Contains(c.Id)==Reviewing).ToArray();
        list.BeginUpdate();
        rebuilding=true;
        try {
            list.Items.Clear();list.Items.AddRange(visible);
            int previous=Array.FindIndex(visible,c=>c.Id==id);
            if(visible.Length>0)list.SelectedIndex=previous>=0?previous:Math.Min(index,visible.Length-1);
        } finally {list.EndUpdate();rebuilding=false;}
        int done=all.Count(c=>mastered.Contains(c.Id));
        counts.Text=String.Format("共 {0} 词　待背 {1}　已背熟 {2}",all.Count,all.Count-done,done);
        Display();
        if(Visible && previousCard!=Current)PlayCurrent();
    }
    void Display() {
        var card=Current;
        displayed=card;
        word.Text=card!=null?card.Word:(Reviewing?"还没有已背熟的词":"本组词单已完成");
        phonetic.Text=card==null?"":card.Phonetic;
        meaning.Text=card!=null&&detailsVisible?card.Meaning:"";
        example.Text=card!=null&&detailsVisible?card.Example:"";
        translation.Text=card!=null&&detailsVisible?card.Translation:"";
        reveal.Text=detailsVisible?"隐藏释义和例句":"显示释义和例句";
        change.Text=Reviewing?"放回待背":"已背熟，移出";
        change.Enabled=sound.Enabled=card!=null;
        next.Enabled=list.Items.Count>1;reveal.Enabled=card!=null;
    }
    async void PlayCurrent() {
        var card=Current;
        if(card==null)return;
        try{await play(card.Word.Split('/')[0].Trim());}
        catch(Exception e){if(!IsDisposed && Current==card)status.Text=e.Message;}
    }
    void ChangeCurrent() {
        var card=Current;if(card==null)return;
        bool restore=Reviewing;int index=list.SelectedIndex;
        try {
            using(var guard=new Mutex(false,@"Local\Cet6PracticeProgressWrite2")) {
                bool held=false;
                try {
                    try {held=guard.WaitOne(3000);} catch(AbandonedMutexException){held=true;}
                    if(!held)throw new IOException("进度正在保存，请再点一次。");
                    var updated=ReadProgress();
                    if(restore)updated.Remove(card.Id);else updated.Add(card.Id);
                    var tmp=progressPath+"."+Guid.NewGuid().ToString("N")+".tmp";
                    try {
                        File.WriteAllLines(tmp,updated.OrderBy(v=>v),Encoding.UTF8);
                        if(File.Exists(progressPath))File.Replace(tmp,progressPath,null);else File.Move(tmp,progressPath);
                    } finally {if(File.Exists(tmp))File.Delete(tmp);}
                    mastered=updated;
                } finally {if(held)guard.ReleaseMutex();}
            }
            RefreshList(null,index);status.Text=card.Word+(restore?" 已放回待背。":" 已移出，可在「已背熟」里找回。");
        }catch(Exception e){status.Text="进度未保存："+e.Message;}
    }
}
