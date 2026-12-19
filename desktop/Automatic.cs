using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Miew {
internal sealed class AutoSwitch:CheckBox {
    internal AutoSwitch(){
        AutoCheck=false;AutoSize=false;Text="自动丢弃 · Tink";TabStop=true;Cursor=Cursors.Hand;
        AccessibleName="自动丢弃，赠给 Tink 的独立存档";Font=Style.FontOf(14,true);
        SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    static int U(int n){return Style.U(n);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.Clear(Parent.BackColor);
        Color text=Enabled?Color.White:Color.FromArgb(165,193,185);
        int end=Width-U(6);
        var track=new Rectangle(end-U(46),(Height-U(24))/2,U(46),U(24));
        using(var shape=Style.Round(track,U(12)))
        using(var pen=new SolidBrush(Checked?Style.Amber:Color.FromArgb(83,116,112)))
            g.FillPath(pen,shape);
        var center=track.Y+track.Height/2;
        int x=Checked?track.Right-U(12):track.X+U(12);
        g.FillEllipse(Brushes.White,x-U(9),center-U(9),U(18),U(18));
        TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,track.Left-U(4),Height),text,
            TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter|TextFormatFlags.SingleLine);
        using(var f=Style.FontOf(11,true))
            TextRenderer.DrawText(g,Checked?"开":"关",f,new Rectangle(Checked?track.Left+U(3):track.Right-U(22),track.Top,U(19),track.Height),
                Checked?Style.Pine:Color.White,TextFormatFlags.NoPadding|TextFormatFlags.VerticalCenter|TextFormatFlags.HorizontalCenter);
        if(Focused&&ShowFocusCues)g.DrawRectangle(Pens.Gold,0,0,Width-2,Height-2);
    }
}
internal sealed partial class MainForm {
    readonly AutoSwitch autoSwitch=new AutoSwitch();
    ActionButton resultButton;
    CancellationTokenSource arm;
    internal Donation LastResult {get;private set;}
    internal bool Automatic {get{return arm!=null;}}
    internal bool CanArm {get{return Current!=null && currentSource.Watchable && Current.Version=="1.2beta";}}
    void ResumeResult(Source source,Save save){
        string prefix=SteamGame.Prefix(source.PathName);
        if(!source.Watchable || prefix==null || save.Version!="1.2beta"){LastResult=null;return;}
        if(LastResult!=null && LastResult.PathName==source.PathName && LastResult.Day==save.Day)return;
        LastResult=new Donation{PathName=source.PathName,Day=save.Day,Prefix=prefix,Ids=new HashSet<long>(),
            Summary="第 "+save.Day+" 天   ·   Miew 独立存档   ·   家中 "+save.HouseCount+" 只",
            Details="已打开独立档，当前显示存档中的实际名单。\r\n本次没有新的捐赠记录。可在下方使用 Steam 启动此档。"};
    }
    void InitAuto(){
        bar.Controls.Add(autoSwitch);
        autoSwitch.Click+=delegate{
            if(Automatic){StopMonitoring();UpdateState();Notice("已关闭自动丢弃并停止监测。原档保持不变。");return;}
            if(Busy||!CanArm)return;
            choosing=true;
            try{
                var answer=MessageBox.Show(this,
                    "将监测 "+currentSource.Name+"，仅处理开启后相邻游戏日新出生、且有先天缺陷或已知疾病的幼猫。\n\n"+
                    "命中时自动另存一份赠给 Tink 的独立存档，计入捐赠和阶段奖励。原存档保持不变。不会改变游戏当前画面或正在运行的进度。\n\n"+
                    "结果生成后请在「查看结果档」按提示用独立档继续。原档之后的进度不会合并进来。仅支持 1.2beta 原版规则，未验证模组或游戏内对话、成就。再次点击开关即可停止。\n\n"+
                    "确认开启自动丢弃并送给 Tink？",
                    "自动丢弃   ·   Tink 独立存档",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
                if(answer==DialogResult.Yes)BeginDonation();
            }finally{choosing=false;}
        };
        resultButton=Btn(this,"查看结果档",ShowResult,true);
        tips.SetToolTip(resultButton,"查看送给 Tink 的幼猫和奖励，复制独立存档的启动参数。");
    }
    void UpdateAuto(){
        autoSwitch.Enabled=Automatic || (!Busy && CanArm);
        autoSwitch.Checked=Automatic;autoSwitch.Invalidate();
        tips.SetToolTip(autoSwitch,Automatic?"关闭后立即停止监测，不会在其他存档上自动恢复。":
            !CanArm?"需打开 1.2beta 的 .sav 文件。压缩包、备份和其他版本仅可预览。":
            "开启后，过夜新生且有先天缺陷或疾病的幼猫会在独立存档中赠给 Tink。");
        resultButton.Text=LastResult!=null && LastResult.Ids.Count==0?"使用独立档":"查看结果档";
        resultButton.Visible=LastResult!=null;resultButton.Enabled=!Busy;
        if(LastResult!=null)resultButton.BringToFront();
        compare.Enabled=compare.Enabled&&!Automatic;
        if(Automatic)mode.Text=Busy?"正在核对…":"自动 · 副本";
    }
    void StopMonitoring(){
        timer.Stop();
        if(arm!=null){arm.Cancel();arm.Dispose();arm=null;}
    }
    internal async void BeginDonation(){
        if(Busy || !CanArm || Automatic)return;
        StopMonitoring();
        var src=currentSource;
        await Run(async delegate{
            var fresh=await ReadStable(src,true);
            if(IsDisposed)return;
            if(!fresh.Comparable(Current) || fresh.Day!=Current.Day)
                throw new InvalidDataException("开启前存档发生变化，请先刷新并确认日期。");
            var npc=await Task.Run(()=>Donate.Ready(fresh));
            await Task.Run(()=>Source.Backup(fresh,backupDirectory));
            if(IsDisposed)return;
            Current=fresh;baseline=null;
            observed.Clear();eligible.Clear();sentToday=false;
            arm=new CancellationTokenSource();timer.Start();
            rendering=true;search.Clear();rendering=false;sort=-1;filter=0;ShowRows();
            Notice("已开启  ·  第 "+fresh.Day+" 天起监测新生批次  ·  Tink "+npc.Label+"  ·  仅另存副本");
        });
    }
    // Keep the first observation for a new day. A healthy kitten that becomes
    // ill later must not be promoted by a same-day refresh or manual comparison.
    readonly HashSet<long> observed=new HashSet<long>();
    readonly Dictionary<long,ulong> eligible=new Dictionary<long,ulong>();
    bool sentToday;
    async Task ApplyMonitoring(Source src,Save next,bool newDay) {
        bool write=false;
        if(Automatic && baseline!=null){
            if(newDay){
                observed.Clear();eligible.Clear();sentToday=false;
                observed.UnionWith(baseline.AllIds);observed.UnionWith(baseline.Family.Keys);
            }
            foreach(var c in next.Cats.Where(x=>x.Candidate)){
                ulong seed;
                if(!observed.Contains(c.Id)){
                    eligible[c.Id]=c.Seed;write=true;
                } else if(!eligible.TryGetValue(c.Id,out seed) || seed!=c.Seed){
                    c.Candidate=false;
                    c.Status="保留 · 初次见到时未确认命中";
                }
            }
            observed.UnionWith(next.AllIds);observed.UnionWith(next.Family.Keys);
            if(write){
                await WriteDonation(src,baseline,next);
                if(!IsDisposed && next.Cats.Any(c=>c.SentInCopy))sentToday=true;
            } else if(sentToday && LastResult!=null){
                MarkSent(LastResult,next);
                next.CompareInfo=LastResult.Summary+"  ·  结果档为生成时的进度";
            } else next.CompareInfo="自动监测中  ·  第 "+next.Day+" 天  ·  已核实 "+next.NewCount+" 只新生，未新增捐赠";
        }
        if(newDay && Watching && !write){
            try{await Task.Run(()=>Source.Backup(next,backupDirectory));}
            catch{if(!IsDisposed)StopMonitoring();throw new IOException("自动备份失败，已停止监测。请检查磁盘空间。");}
        }
    }
    static void MarkSent(Donation saved,Save next){
        foreach(Cat cat in next.Cats.Where(c=>saved.Ids.Contains(c.Id) && c.Candidate)){
            cat.SentInCopy=true;cat.Status="已在独立副本中赠给 Tink · 原档保留";
        }
    }
    static async Task<Save> ReadStable(Source source,bool watching){
        for(int tryNo=0;;tryNo++){
            try{
                var data=await Task.Run(()=>source.Load());
                if(watching){
                    await Task.Delay(200);
                    if(File.GetLastWriteTimeUtc(source.PathName)!=data.Stamp)
                        throw new IOException("存档仍在更新，请待完成后重新监测。");
                }
                return data;
            }catch(IOException){
                if(!watching || tryNo>=4)throw;
            }
            await Task.Delay(350);
        }
    }
    async Task WriteDonation(Source src,Save prior,Save next) {
        var token=arm.Token;
        try{
            var saved=await Task.Run(()=>Donate.Create(src,prior,next,backupDirectory,token,eligible));
            if(IsDisposed || saved==null)return;
            LastResult=saved;
            MarkSent(saved,next);
            next.CompareInfo=saved.Summary+"  ·  请查看结果档";
        }catch(OperationCanceledException){
            next.CompareInfo="已停止，取消本次捐赠。原档未改动。";
        }catch(Exception ex){
            if(IsDisposed)return;
            StopMonitoring();next.CompareInfo="自动捐赠已停止。"+Explain(ex);
        }
    }
    internal Form ResultDialog(Donation item){
        var win=new Form{Text="Tink 捐赠结果   ·   Miew",Font=Style.FontOf(14),BackColor=Style.Base,AutoScaleMode=AutoScaleMode.None,
            ClientSize=new Size(U(670),U(467)),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,
            ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,Icon=Icon};
        Caption(win,item.Summary,16,Style.Pine,true).SetBounds(U(22),U(10),U(626),U(40));
        var cats=new TextBox{Multiline=true,ReadOnly=true,BackColor=Color.White,ScrollBars=ScrollBars.Vertical,Text=item.Details};
        win.Controls.Add(cats);cats.SetBounds(U(24),U(56),U(622),U(97));
        Caption(win,"独立存档   ·   1 号槽位",14,Style.Pine,true).SetBounds(U(22),U(159),U(610),U(30));
        var path=new TextBox{ReadOnly=true,Text=item.PathName,BackColor=Color.White};
        win.Controls.Add(path);path.SetBounds(U(24),U(190),U(622),U(29));
        Caption(win,"退出游戏，确认该文件在当前账号的 saves 目录，再点「用 Steam 启动」并选择 1 号槽。也可把参数贴入游戏属性的启动选项，移除参数可返回原档。",14,Style.Ink)
            .SetBounds(U(22),U(221),U(626),U(61));
        var option=new TextBox{ReadOnly=true,Text=item.Launch,Font=Style.FontOf(16,true),BackColor=Color.White};
        win.Controls.Add(option);option.SetBounds(U(24),U(293),U(461),U(34));
        var note=Caption(win,"请核对日期和名单。打开副本后，需重新开启自动丢弃才能监测该档。",13,Style.Rust);
        note.SetBounds(U(22),U(333),U(626),U(52));
        Btn(win,"复制启动参数",delegate{
            try{Clipboard.SetText(item.Launch);note.Text="启动参数已复制。请保留你原有的其他启动选项。";}
            catch{option.Focus();option.SelectAll();note.Text="剪贴板暂时不可用，可手动复制已选中的参数。";}
        },true).SetBounds(U(500),U(286),U(146),U(39));
        Btn(win,"打开所在目录",delegate{
            try{Process.Start(new ProcessStartInfo{FileName=Path.GetDirectoryName(item.PathName),UseShellExecute=true});}
            catch{note.Text="打开失败，请复制文件路径手动查看。";}
        }).SetBounds(U(24),U(398),U(144),U(42));
        var load=Btn(win,"查看副本名单",delegate{win.DialogResult=DialogResult.OK;},true);
        load.SetBounds(U(180),U(398),U(149),U(42));
        var play=Btn(win,"用 Steam 启动",delegate{
            try{
                SteamGame.Start(item);win.DialogResult=DialogResult.OK;
            }catch(InvalidDataException ex){note.Text=ex.Message;}
            catch{note.Text="未能打开 Steam。请检查安装路径或使用上方的启动参数。";}
        },false,true);
        play.SetBounds(U(341),U(398),U(172),U(42));
        var close=Btn(win,"关闭",delegate{win.DialogResult=DialogResult.Cancel;});
        close.SetBounds(U(533),U(398),U(113),U(42));win.CancelButton=close;win.ActiveControl=close;
        return win;
    }
    void ShowResult(){
        var item=LastResult;if(item==null || Busy)return;
        choosing=true;
        try{
            using(var win=ResultDialog(item)){
                if(win.ShowDialog(this)==DialogResult.OK)OpenPath(item.PathName);
            }
        }finally{choosing=false;}
    }
}
}
