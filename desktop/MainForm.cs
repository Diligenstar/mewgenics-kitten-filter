using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Miew {
internal sealed partial class MainForm:Form {
    readonly Surface bar=new Surface(), section=new Surface(), detail=new Surface(), welcome=new Surface();
    readonly ComboBox files=new ComboBox();
    readonly TextBox search=new TextBox();
    readonly CatGrid grid=new CatGrid();
    readonly Metric[] metrics=new Metric[6];
    readonly ToolTip tips=new ToolTip{AutoPopDelay=12000,InitialDelay=400,ReshowDelay=200};
    readonly Timer timer=new Timer{Interval=2500};
    readonly Label header,subtitle,info,message,selected,subselected,findLabel,tally,emptyTitle,emptyTip,emptyFilter,mode,foot;
    readonly ActionButton open,discover,refresh,backup,compare,watch,more,openEmpty,folder,export,clear;
    internal Save Current {get;private set;}
    internal bool Watching {get{return timer.Enabled;}}
    internal int VisibleCount {get{return grid.Rows.Count;}}
    internal bool Busy {get;private set;}
    internal string Message {get{return message.Text;}}
    Save baseline;
    Source currentSource;
    int filter,sort=-1;bool desc,loadingList,rendering,choosing,ready;
    readonly string initialFile,appData,backupDirectory;
    readonly string[] categories={"全部猫咪","近期幼猫","带有疾病","先天缺陷","本批新生","筛选候选"};
    readonly string[] explains={
        "房屋和冒险队中的全部猫咪。点击表头可以排序。",
        "年龄不超过 1 天、有双亲记录、未成年的屋内幼猫。单份存档只能显示近期幼猫。",
        "只根据两个疾病槽判断。包括游戏中可能有益的疾病。",
        "限定部位和缺陷编号，普通性状不计入。",
        "只显示跨相邻两天核实的新生幼猫。请对比旧档或监测过夜。",
        "仅限本批核实出生且具有指定缺陷或疾病的幼猫。仅在开启自动丢弃后才会向独立副本写入捐赠。"
    };
    static int U(int x){return Style.U(x);}
    static Label Caption(Control parent,string text,float size,Color color,bool bold=false){
        var l=new Label{Text=text,AutoSize=false,TextAlign=ContentAlignment.MiddleLeft,
            ForeColor=color,Font=Style.FontOf(size,bold),AutoEllipsis=true,UseMnemonic=false,BackColor=Color.Transparent};
        parent.Controls.Add(l);return l;
    }
    static ActionButton Btn(Control parent,string caption,Action action,bool primary=false,bool hi=false) {
        var b=new ActionButton{Text=caption,Primary=primary,Highlight=hi};
        b.Click+=delegate{action();};parent.Controls.Add(b);return b;
    }
    public MainForm(string file=null,string appRoot=null,string backupRoot=null) {
        initialFile=file;appData=appRoot;backupDirectory=backupRoot??Source.BackupFolder();
        AutoScaleMode=AutoScaleMode.None;Font=Style.FontOf(14);BackColor=Style.Base;
        DoubleBuffered=true;Text="Miew   ·   喵喵的结合   |   新生幼猫筛选";
        StartPosition=FormStartPosition.CenterScreen;
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        MinimumSize=new Size(U(918),U(592));
        var work=Screen.PrimaryScreen.WorkingArea;
        ClientSize=new Size(Math.Min(U(1140),work.Width-U(44)),Math.Min(U(762),work.Height-U(80)));
        bar.BackColor=Style.Pine;
        Controls.AddRange(new Control[]{bar,section,detail,welcome});
        bar.Paint+=delegate(object sender,PaintEventArgs e){Style.Mark(e.Graphics,new Rectangle(U(22),U(12),U(55),U(55)));};
        header=Caption(bar,"新生幼猫筛选",24,Color.White,true);
        subtitle=Caption(bar,"MEWGENICS     /     MIEW   0.3.0",11,Color.FromArgb(178,215,204),true);
        mode=Caption(bar,"本地只读",14,Style.Amber,true);
        mode.TextAlign=ContentAlignment.MiddleRight;
        discover=Btn(bar,"自动查找",delegate{Discover();});
        open=Btn(bar,"选择存档…",delegate{SelectFile(false);},false,true);
        more=Btn(bar,"帮助",ShowHelp);
        InitAuto();
        section.BackColor=Color.White;
        files.DropDownStyle=ComboBoxStyle.DropDownList;files.FlatStyle=FlatStyle.Standard;
        files.Font=Style.FontOf(15);files.IntegralHeight=false;files.DropDownHeight=U(280);
        files.AccessibleName="切换存档或备份";
        files.SelectionChangeCommitted+=delegate{
            if(loadingList || Busy)return;
            var choice=files.SelectedItem as Source;
            if(choice!=null && choice!=currentSource)SwitchTo(choice);
        };
        section.Controls.Add(files);
        info=Caption(section,"尚未打开存档",14,Style.Muted,true);
        refresh=Btn(section,"刷新",delegate{Reload(false);});
        backup=Btn(section,"创建备份",Backup);
        folder=Btn(section,"备份目录",ShowBackups);
        tips.SetToolTip(backup,"把当前读取的完整快照另存到本机独立目录，不覆盖已有文件。");
        tips.SetToolTip(folder,backupDirectory);
        for(int i=0;i<metrics.Length;i++){
            int index=i;var metric=metrics[i]=new Metric{Text=categories[i]};
            if(i==2||i==3||i==5)metric.Accent=Style.Rust;
            metric.Click+=delegate{SetFilter(index);};
            Controls.Add(metric);tips.SetToolTip(metric,explains[i]);
        }
        findLabel=Caption(this,"搜索",14,Style.Muted,true);
        Controls.Add(search);search.Font=Style.FontOf(15);
        search.AccessibleName="搜索名字、编号、疾病或部位";
        search.TextChanged+=delegate{if(!rendering)ShowRows();};
        tips.SetToolTip(search,"输入名称、编号、房间、疾病或部位。按 Esc 清除。");
        clear=Btn(this,"清空",delegate{search.Clear();SetFilter(0);});
        tally=Caption(this,"",13,Style.Muted);tally.TextAlign=ContentAlignment.MiddleLeft;
        export=Btn(this,"导出清单",Export);
        compare=Btn(this,"对比旧档…",delegate{SelectFile(true);});
        watch=Btn(this,"开始监测",ToggleWatch,true);
        tips.SetToolTip(watch,"定期检查所选 .sav，发现跨天存档后自动比对新生幼猫。不会向游戏发送操作。");
        tips.SetToolTip(compare,"选择同一进度前一天的 .sav 或 .savbackup，查看本批新生及候选。");
        Controls.Add(grid);
        grid.SelectionChanged+=delegate{if(!rendering)ShowDetails();};
        grid.CellDoubleClick+=delegate(object sender,DataGridViewCellEventArgs e){if(e.RowIndex>=0)CatDetails();};
        grid.ColumnHeaderMouseClick+=delegate(object sender,DataGridViewCellMouseEventArgs e){
            if(e.ColumnIndex<0)return;desc=sort==e.ColumnIndex?!desc:false;sort=e.ColumnIndex;ShowRows();
        };
        emptyFilter=Caption(this,"",15,Style.Muted);emptyFilter.TextAlign=ContentAlignment.MiddleCenter;
        emptyFilter.BackColor=Color.White;emptyFilter.BringToFront();
        detail.BackColor=Color.White;
        selected=Caption(detail,"",14,Style.Pine,true);
        subselected=Caption(detail,"",13,Style.Muted);
        message=Caption(this,"",14,Style.Teal,true);
        foot=Caption(this,"",12,Style.Muted);
        welcome.BackColor=Color.White;
        welcome.Paint+=delegate(object sender,PaintEventArgs e){
            Style.Mark(e.Graphics,new Rectangle((welcome.Width-U(86))/2,welcome.Height/2-U(144),U(86),U(86)));
        };
        emptyTitle=Caption(welcome,"正在查找本机存档…",23,Style.Pine,true);
        emptyTip=Caption(welcome,"",15,Style.Muted);
        emptyTitle.TextAlign=emptyTip.TextAlign=ContentAlignment.MiddleCenter;
        openEmpty=Btn(welcome,"选择自己的存档",delegate{SelectFile(false);},true);
        welcome.BringToFront();
        AllowDrop=true;
        DragEnter+=delegate(object s,DragEventArgs e){if(!Busy && e.Data.GetDataPresent(DataFormats.FileDrop))e.Effect=DragDropEffects.Copy;};
        DragDrop+=delegate(object s,DragEventArgs e){var paths=e.Data.GetData(DataFormats.FileDrop) as string[];if(paths!=null&&paths.Length>0)OpenPath(paths[0]);};
        KeyPreview=true;KeyDown+=delegate(object sender,KeyEventArgs e){
            if(e.Control&&e.KeyCode==Keys.O){e.SuppressKeyPress=true;SelectFile(false);}
            if(e.Control&&e.KeyCode==Keys.F&&Current!=null){e.SuppressKeyPress=true;search.Focus();search.SelectAll();}
            if(e.KeyCode==Keys.F5 && !Busy){e.SuppressKeyPress=true;if(Current==null)Discover();else Reload(false);}
            if(e.KeyCode==Keys.Escape && !Busy){search.Clear();SetFilter(0);}
            if(e.KeyCode==Keys.Enter && grid.Focused){e.SuppressKeyPress=true;CatDetails();}
        };
        timer.Tick+=delegate{if(!Busy&&!choosing && currentSource!=null && Current!=null &&
            File.GetLastWriteTimeUtc(currentSource.PathName)!=Current.Stamp) Reload(true);};
        FormClosed+=delegate{StopMonitoring();timer.Dispose();tips.Dispose();};
        Shown+=delegate{if(initialFile!=null)OpenPath(initialFile);else Discover();};
        ready=true;Arrange();UpdateState();
    }
    protected override void OnResize(EventArgs e){base.OnResize(e);if(ready&&WindowState!=FormWindowState.Minimized)Arrange();}
    void Arrange(){
        SuspendLayout();
        int w=ClientSize.Width,h=ClientSize.Height,margin=U(22),span=w-2*margin;
        bar.SetBounds(0,0,w,U(79));header.SetBounds(U(89),U(7),U(175),U(39));
        subtitle.SetBounds(U(91),U(44),U(200),U(23));
        int right=w-margin;
        more.SetBounds(right-U(68),U(20),U(68),U(39));
        open.SetBounds(right-U(198),U(20),U(119),U(39));
        discover.SetBounds(right-U(312),U(20),U(104),U(39));
        mode.SetBounds(right-U(606),U(19),U(110),U(40));
        autoSwitch.SetBounds(right-U(489),U(19),U(164),U(40));
        section.SetBounds(0,U(79),w,U(62));
        files.SetBounds(margin,U(17),Math.Max(U(150),span-U(615)),U(30));
        files.DropDownWidth=Math.Max(files.Width,Math.Min(span,U(750)));
        info.SetBounds(right-U(598),U(12),U(308),U(37));
        refresh.SetBounds(right-U(281),U(13),U(72),U(36));
        backup.SetBounds(right-U(201),U(13),U(96),U(36));
        folder.SetBounds(right-U(97),U(13),U(97),U(36));
        int step=(span+U(10))/6;
        for(int i=0;i<6;i++)metrics[i].SetBounds(margin+step*i,U(155),i==5?span-step*i:step-U(10),U(60));
        findLabel.SetBounds(margin,U(223),U(43),U(39));
        search.SetBounds(margin+U(43),U(230),Math.Min(U(240),span-U(615)),U(30));
        clear.SetBounds(search.Right+U(8),U(225),U(60),U(34));
        tally.SetBounds(clear.Right+U(9),U(223),Math.Max(1,right-U(366)-clear.Right),U(39));
        export.SetBounds(right-U(345),U(224),U(100),U(37));
        compare.SetBounds(right-U(236),U(224),U(114),U(37));
        watch.SetBounds(right-U(113),U(224),U(113),U(37));
        grid.SetBounds(margin,U(272),span,Math.Max(U(104),h-U(409)));
        emptyFilter.SetBounds(margin+U(5),grid.Top+U(40),span-U(10),Math.Max(U(56),grid.Height-U(46)));
        detail.SetBounds(margin,grid.Bottom+U(1),span,U(64));
        selected.SetBounds(U(12),U(6),span-U(24),U(26));subselected.SetBounds(U(12),U(31),span-U(24),U(25));
        message.SetBounds(margin,h-U(66),span-U(137),U(30));
        resultButton.SetBounds(right-U(124),h-U(64),U(124),U(35));
        foot.SetBounds(margin,h-U(36),span-U(137),U(24));
        welcome.SetBounds(margin,U(158),span,Math.Max(U(274),h-U(231)));
        int mid=welcome.Height/2;
        emptyTitle.SetBounds(0,mid-U(51),span,U(45));
        emptyTip.SetBounds(U(24),mid-U(3),span-U(48),U(62));
        openEmpty.SetBounds((span-U(176))/2,mid+U(76),U(176),U(44));
        ResumeLayout();
    }
    void UpdateState(){
        bool has=Current!=null, access=has&&!Busy;
        Cursor=Busy?Cursors.WaitCursor:Cursors.Default;
        welcome.Visible=!has;
        foreach(Control c in new Control[]{grid,detail,search,findLabel,tally,export,clear,watch,compare})c.Visible=has;
        foreach(Metric m in metrics)m.Visible=has;
        emptyFilter.Visible=has&&grid.Rows.Count==0;
        discover.Enabled=open.Enabled=openEmpty.Enabled=!Busy;
        backup.Enabled=refresh.Enabled=compare.Enabled=files.Enabled=access;
        export.Enabled=access && grid.Rows.Count>0;
        watch.Enabled=access && currentSource.Watchable;
        watch.Text=Watching?"停止监测":"开始监测";
        mode.Text=Busy?"正在读取…":Watching?"监测中  ·  只读":"本地只读";
        UpdateAuto();
        if(has) {
            info.Text=String.Format("第 {0} 天   ·   家中 {1}   ·   冒险 {2}   ·   {3}",Current.Day,Current.HouseCount,Current.AwayCount,Current.Version);
            foot.Text=(Current.IsArchive?"压缩包快照   ·   ":"")+Current.Origin+"    |    "+Current.Stamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            tips.SetToolTip(foot,foot.Text);tips.SetToolTip(files,Current.Origin);
            tips.SetToolTip(watch,!currentSource.Watchable?"监测需要选择游戏正在使用的 .sav 文件。备份和压缩包仅供查看。":"每 2.5 秒检查所选存档有无变化。监测期间按天建立本地备份。");
        } else {
            foot.Text="查找位置    %APPDATA%\\Glaiel Games\\Mewgenics\\用户编号\\saves";
            if(!Busy)emptyTitle.Text="打开你的游戏存档";
            emptyTip.Text="选择 .sav 或 .savbackup 文件，也可以将存档、文件夹或压缩包拖到这里。\n所有数据仅在本机读取，不需要启动游戏。";
        }
    }
    void Notice(string text,bool error=false){
        message.Text=text;message.ForeColor=error?Style.Rust:Style.Teal;tips.SetToolTip(message,text);
    }
    internal static string Explain(Exception ex){
        var e=ex.GetBaseException();
        if(e is UnauthorizedAccessException)return "目录权限不足，请检查存档及备份目录。";
        if(e is FileNotFoundException)return "找不到这个文件，请重新选择存档。";
        if(e is IOException || e is InvalidDataException)return e.Message;
        return "无法打开此文件。请确认存档完整，或先将压缩包解压后再打开。";
    }
    async Task Run(Func<Task> action) {
        if(Busy)return;
        Busy=true;UpdateState();
        try {await action();}
        catch(Exception ex){
            if(!IsDisposed){
                bool stopping=Automatic;
                if(stopping)StopMonitoring();
                Notice((stopping?"自动丢弃已停止，原档未改动。":Current==null?"":"仍显示上次读取的存档。")+Explain(ex),true);
            }
        } finally {
            Busy=false;
            if(!IsDisposed){if(files.SelectedItem!=currentSource)files.SelectedItem=currentSource;UpdateState();}
        }
    }
    internal async void Discover(){
        await Run(async delegate{
            Notice("正在查找当前 Windows 用户的游戏存档…");
            var found=await Task.Run(()=>Source.Detect(appData));
            if(found.Count==0){Notice("未在默认位置找到存档。请点击「选择存档」手动打开。");return;}
            await OpenChoices(found);
        });
    }
    internal async void OpenPath(string path){
        await Run(async delegate{
            var list=await Task.Run(()=>Source.ListPath(path));
            await OpenChoices(list);
        });
    }
    async Task OpenChoices(List<Source> sources){
        if(sources.Count==0)throw new InvalidDataException("没有找到 .sav 或 .savbackup。");
        Exception last=null;
        foreach(var source in sources.Take(16)){
            Save next;
            try{next=await Task.Run(()=>source.Load());}
            catch(Exception ex){if(last==null)last=ex;continue;}
            if(IsDisposed)return;
            loadingList=true;
            try{files.Items.Clear();files.Items.AddRange(sources.ToArray());files.SelectedItem=source;}
            finally{loadingList=false;}
            Adopt(source,next);
            return;
        }
        throw last??new InvalidDataException("没有可读取的存档。");
    }
    async void SwitchTo(Source source){
        await Run(async delegate{
            Save next=await Task.Run(()=>source.Load());
            if(!IsDisposed)Adopt(source,next);
        });
    }
    internal void Adopt(Source source,Save next) {
        StopMonitoring();baseline=null;currentSource=source;Current=next;
        ResumeResult(source,next);
        if(!files.Items.Contains(source))files.Items.Add(source);files.SelectedItem=source;
        rendering=true;search.Clear();rendering=false;
        filter=0;sort=-1;desc=false;
        ShowRows();UpdateState();
        if(grid.Rows.Count>0){grid.CurrentCell=grid.Rows[0].Cells[0];grid.FirstDisplayedScrollingRowIndex=0;}
        Notice(Current.IsArchive?"已读取压缩包，左上角可切换。开启自动丢弃请先解压，再选择 1.2beta 的 .sav。":
            !source.Watchable?"正在查看备份。要监测新生批次，请打开游戏使用的 .sav。":
            next.Version!="1.2beta"?"当前版本 "+next.Version+" 仅支持预览。自动赠送给 Tink 需要 1.2beta。":
            LastResult!=null?"已打开独立档。若要继续监测此档，请重新开启右上方的自动丢弃。":next.CompareInfo);
    }
    internal async void Reload(bool automatic){
        if(currentSource==null)return;
        await Run(async delegate{
            Source src=currentSource;
            Save next=await ReadStable(src,Watching);
            if(IsDisposed)return;
            if(Watching && next.Day!=Current.Day && (next.Day!=Current.Day+1 || !next.Comparable(Current))){
                StopMonitoring();baseline=null;
                next.CompareInfo="监测已停止。检测到跨天、读档回退或进度切换，请核对存档后重新开始。";
            } else if(Watching && next.Day==Current.Day && !next.Comparable(Current)){
                StopMonitoring();baseline=null;
                next.CompareInfo="监测已停止，无法核对同一进度。";
            } else {
                if(next.Day!=Current.Day)baseline=Current;
                if(baseline!=null)next.Compare(baseline);
                else next.CompareInfo=Watching?"监测中。已记录当前进度，等待游戏过夜并保存。":"已刷新。尚无相邻两天的出生对比。";
                if(Watching)await ApplyMonitoring(src,next,next.Day!=Current.Day);
            }
            if(IsDisposed)return;
            bool dayChanged=Current.Day!=next.Day;
            Current=next;
            if(LastResult!=null && LastResult.PathName==src.PathName && LastResult.Day!=next.Day)ResumeResult(src,next);
            if(dayChanged){
                rendering=true;search.Clear();rendering=false;
                sort=-1;desc=false;filter=next.NewCount>0?4:0;
            }
            ShowRows();
            if(dayChanged && grid.Rows.Count>0){
                grid.CurrentCell=grid.Rows[0].Cells[0];grid.FirstDisplayedScrollingRowIndex=0;
            }
            Notice(next.CompareInfo,(automatic&&!Watching) || next.CompareInfo.StartsWith("自动捐赠已停止"));
        });
    }
    internal void ApplyComparison(Save old) {
        Current.Compare(old);baseline=Current.Comparable(old) && Current.Day==old.Day+1?old:null;
        rendering=true;search.Clear();rendering=false;
        SetFilter(Current.NewCount>0?4:0);Notice(Current.CompareInfo,baseline==null);
    }
    internal void ComparePath(string path){CompareSource(new Source(path));}
    internal async void CompareSource(Source oldSource) {
        if(Current==null||Automatic)return;
        await Run(async delegate{
            var old=await Task.Run(()=>oldSource.Load());
            if(!IsDisposed)ApplyComparison(old);
        });
    }
    void SelectFile(bool comparing){
        if(Busy)return;
        if(comparing && currentSource!=null && currentSource.Packed){
            var menu=new ContextMenuStrip{Font=Style.FontOf(14)};
            menu.Items.Add("从电脑选择旧存档…",null,delegate{Pick(true);});
            menu.Items.Add(new ToolStripSeparator());
            foreach(Source other in files.Items){
                if(other==currentSource)continue;
                Source item=other;
                menu.Items.Add(item.Name,null,delegate{CompareSource(item);});
            }
            menu.Closed+=delegate{BeginInvoke(new Action(menu.Dispose));};
            menu.Show(compare,new Point(0,compare.Height));return;
        }
        Pick(comparing);
    }
    void Pick(bool comparing) {
        choosing=true;
        try{
            using(var dialog=new OpenFileDialog()){
                dialog.Title=comparing?"选择同一进度前一天的存档副本":"选择喵喵的结合存档";
                dialog.Filter=comparing?"存档和备份|*.sav;*.savbackup":"存档、备份或压缩包|*.sav;*.savbackup;*.rar;*.zip|存档文件|*.sav;*.savbackup|压缩包|*.rar;*.zip";
                dialog.CheckFileExists=true;dialog.RestoreDirectory=true;
                if(currentSource!=null){
                    string dir=Path.GetDirectoryName(currentSource.PathName);
                    if(comparing&&Directory.Exists(Path.Combine(dir,"backups")))dir=Path.Combine(dir,"backups");
                    dialog.InitialDirectory=dir;
                }
                if(dialog.ShowDialog(this)!=DialogResult.OK)return;
                if(comparing)ComparePath(dialog.FileName);else OpenPath(dialog.FileName);
            }
        }finally{choosing=false;}
    }
    async void Backup(){
        if(Current==null)return;
        await Run(async delegate{
            var path=await Task.Run(()=>Source.Backup(Current,backupDirectory));
            if(!IsDisposed)Notice("已保存独立副本  "+Path.GetFileName(path)+"，点击「备份目录」查看。");
        });
    }
    void ShowBackups(){
        try{
            var path=backupDirectory;Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo{FileName=path,UseShellExecute=true});
        }catch{Notice("无法打开备份目录，请检查本地应用数据目录权限。",true);}
    }
    internal async void ToggleWatch(){
        if(Watching){StopMonitoring();UpdateState();Notice("监测和自动丢弃已停止。当前清单仍可查看。");return;}
        if(Current==null || !currentSource.Watchable)return;
        await Run(async delegate{
            var fresh=await Task.Run(()=>currentSource.Load());
            if(!fresh.Comparable(fresh))throw new InvalidDataException("缺少可核对的家谱、存档归属或版本信息。当前文件仅供浏览。");
            await Task.Run(()=>Source.Backup(fresh,backupDirectory));
            if(IsDisposed)return;
            baseline=null;Current=fresh;timer.Start();ShowRows();
            Notice("已备份并开始监测。游戏过夜保存后会核对新生幼猫，仅标记候选。");
        });
    }
    internal void SetFilter(int index){filter=index;ShowRows();}
    internal void Find(string value){search.Text=value;}
    static bool Match(Cat c,int index) {
        switch(index){
            case 1:return c.Recent;
            case 2:return c.Conditions.Count>0;
            case 3:return c.Defects.Count>0;
            case 4:return c.Newborn;
            case 5:return c.Candidate;
            default:return true;
        }
    }
    object SortField(Cat c){
        switch(sort){
            case 0:return c.Name;
            case 1:return c.Id;
            case 2:return c.Age;
            case 3:return c.Where;
            case 4:return c.Defect;
            case 5:return c.Disease;
            case 6:return c.Summary;
            default:return 0;
        }
    }
    void ShowRows(){
        if(Current==null)return;
        long selectedId=grid.CurrentRow==null?-1:((Cat)grid.CurrentRow.Tag).Id;
        string q=search.Text.Trim();
        var rows=Current.Cats.Where(c=>Match(c,filter));
        if(q.Length>0)rows=rows.Where(c=>String.Join(" ",c.Id,c.Name,c.Where,c.Disease,c.Defect,c.Slot1,c.Slot2,c.Summary).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        if(sort<0)rows=rows.OrderByDescending(c=>c.Candidate).ThenByDescending(c=>c.Newborn).ThenByDescending(c=>c.Recent)
            .ThenByDescending(c=>c.Conditions.Count+c.Defects.Count>0).ThenBy(c=>c.Away).ThenByDescending(c=>c.Id);
        else rows=desc?rows.OrderByDescending(SortField):rows.OrderBy(SortField);
        rendering=true;grid.SuspendLayout();
        try {
            grid.Rows.Clear();
            foreach(DataGridViewColumn col in grid.Columns)col.HeaderCell.SortGlyphDirection=col.Index!=sort?SortOrder.None:desc?SortOrder.Descending:SortOrder.Ascending;
            int selection=-1;
            foreach(Cat c in rows){
                int i=grid.Rows.Add(c.Name,c.Id.ToString(),c.Age<0?"未知":c.Age+" 天",c.Where,c.Defect,c.Disease,c.Summary);
                var r=grid.Rows[i];r.Tag=c;
                if(c.Id==selectedId)selection=i;
                r.Cells[6].Style.ForeColor=c.Candidate||c.Problem!=""?Style.Rust:c.Recent||c.Newborn?Style.Teal:Style.Muted;
                r.Cells[6].ToolTipText=c.Problem==""?c.Status:c.Problem;
                if(c.Conditions.Count>0){r.Cells[5].Style.ForeColor=Style.Rust;r.Cells[5].ToolTipText=c.Slot1+" / "+c.Slot2;}
                if(c.Defects.Count>0)r.Cells[4].Style.ForeColor=Style.Rust;
            }
            if(selection>=0)grid.CurrentCell=grid.Rows[selection].Cells[0];
        }finally{rendering=false;grid.ResumeLayout();}
        for(int i=0;i<6;i++){
            var m=metrics[i];m.Count=Current.Cats.Count(c=>Match(c,i));m.Active=filter==i;
            m.AccessibleName=categories[i]+" "+m.Count;m.Invalidate();
        }
        tally.Text=String.Format("显示 {0} / {1} 只",grid.Rows.Count,Current.Cats.Count);
        emptyFilter.Visible=grid.Rows.Count==0;
        emptyFilter.Text=q.Length>0?"没有匹配的猫咪。请换个关键词或清空搜索。":
          filter==4||filter==5?"没有符合条件的记录。请对比前一天的存档，或开启监测后在游戏中过夜。":
          filter==0?"此进度暂无房屋或冒险猫咪。":"当前存档没有符合此条件的猫咪。";
        export.Enabled=grid.Rows.Count>0 && !Busy;
        ShowDetails();
    }
    Cat SelectedCat(){return grid.CurrentRow==null?null:grid.CurrentRow.Tag as Cat;}
    static string ParentInfo(Cat c){
        return c.HasParents?String.Format("双亲  #{0} / #{1}",c.Father,c.Mother):"未记录完整双亲";
    }
    void ShowDetails(){
        Cat c=SelectedCat();
        if(c==null){selected.Text=categories[filter];subselected.Text=explains[filter];return;}
        selected.Text=String.Format("{0}    #{1}      {2}      {3}      {4}",c.Name,c.Id,
            c.Age<0?"出生日未知":"出生于第 "+c.Birth+" 天",ParentInfo(c),c.Problem!=""?"保留 · "+c.Problem:c.Status);
        subselected.Text="先天缺陷   "+c.Defect+"          疾病   "+c.Disease+"          双击行查看详情";
        tips.SetToolTip(selected,selected.Text);tips.SetToolTip(subselected,subselected.Text);
    }
    void CatDetails(){
        Cat c=SelectedCat();if(c==null)return;
        string text=String.Format("{0}   #{1}    {2}    {3}\n\n{4}\n出生日期   {5}\n{6}\n\n先天缺陷   {7}\n疾病   {8}\n疾病原始标识   {9} / {10}\n\n{11}",
            c.Name,c.Id,c.Where,c.Sex==0?"公猫":c.Sex==1?"母猫":c.Sex==2?"其他":"未知",
            c.Age<0?"年龄未知":c.Age+" 天",c.Age<0?"未知":"第 "+c.Birth+" 天",ParentInfo(c),
            c.Defect,c.Disease,c.Slot1,c.Slot2,c.Problem!=""?"保留 · "+c.Problem:c.Status);
        MessageBox.Show(this,text,"猫咪详情",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
    static string Field(object value){
        var s=Convert.ToString(value).Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
        if("=+-@".Any(c=>s.TrimStart().StartsWith(c.ToString(),StringComparison.Ordinal)))s="'"+s;
        return "\""+s.Replace("\"","\"\"")+"\"";
    }
    internal void WriteCsv(string path){
        if(!path.EndsWith(".csv",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请选择 .csv 文件名。");
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var writer=new StreamWriter(stream,new UTF8Encoding(true))){
            writer.WriteLine("名字,编号,年龄（天）,位置,先天缺陷,疾病,疾病槽一,疾病槽二,结果,依据");
            foreach(DataGridViewRow r in grid.Rows){
                var c=(Cat)r.Tag;
                writer.WriteLine(String.Join(",",new object[]{c.Name,c.Id,c.Age,c.Where,c.Defect,c.Disease,c.Slot1,c.Slot2,c.Summary,c.Problem!=""?c.Problem:c.Status}.Select(Field)));
            }
        }
    }
    void Export(){
        if(Current==null)return;
        choosing=true;
        try{
            using(var d=new SaveFileDialog{Filter="CSV 清单|*.csv",AddExtension=true,DefaultExt="csv",FileName="猫咪清单-第"+Current.Day+"天-"+DateTime.Now.ToString("HHmmss")+".csv"}){
                if(d.ShowDialog(this)!=DialogResult.OK)return;
                if(File.Exists(d.FileName)){Notice("文件已存在，请另选文件名。",true);return;}
                WriteCsv(d.FileName);Notice("已导出当前显示的 "+grid.Rows.Count+" 条记录。");
            }
        }catch(Exception ex){Notice(Explain(ex),true);}finally{choosing=false;}
    }
    void ShowHelp(){
        MessageBox.Show(this,
            "1. 自动查找会读取当前账户下的游戏存档。也可选择或拖入 .sav、.savbackup、RAR、ZIP，用下拉框切换。\n\n"+
            "2. 点击数字切换筛选，搜索名字、编号、疾病或部位。双击猫咪查看双亲和疾病标识。疾病中文名是参考译名。\n\n"+
            "3. 近期幼猫按当前状态显示。本批新生要求对比同一进度相邻两天，并核对编号、出生日期、双亲、是否在家及身份信息。旧猫和不确定的个体全部保留。\n\n"+
            "4. 打开游戏使用的 .sav，点击「开始监测」，游戏过夜保存后自动比对。开始和跨天时会创建本地备份。点击「停止监测」或关闭程序即可停止。\n\n"+
            "5. 1.2beta 原版 .sav 可开启「自动丢弃 · Tink」。只处理开启后过夜新生、身份确定且有先天缺陷或疾病的猫。赠送和奖励写入新文件。不会改写原档或运行中的游戏。\n\n6. 在「查看结果档」复制 -savefilename 参数，按提示重启游戏后进入 1 号槽。手动对比和压缩包仅供预览。按 Ctrl+O 打开，Ctrl+F 搜索，F5 刷新。",
            "使用帮助   ·   Miew 0.3.0",MessageBoxButtons.OK,MessageBoxIcon.Information);
    }
}
internal static class Program {
    [STAThread] static void Main(string[] args){
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException+=delegate(object s,System.Threading.ThreadExceptionEventArgs e){
            MessageBox.Show(MainForm.Explain(e.Exception),"Miew",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        };
        try {
            var work=Screen.PrimaryScreen.WorkingArea;
            using(var g=Graphics.FromHwnd(IntPtr.Zero))
                Style.Scale=Math.Max(0.70f,Math.Min(g.DpiX/96f,Math.Min(work.Width/960f,work.Height/650f)));
            Application.Run(new MainForm(args.Length>0?args[0]:null));
        } catch(Exception ex){MessageBox.Show(MainForm.Explain(ex),"Miew",MessageBoxButtons.OK,MessageBoxIcon.Error);}
    }
}
}
