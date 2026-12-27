using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
[assembly: System.Reflection.AssemblyVersion("1.3.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.3.2.0")]
namespace SteedBuilder {
internal class Window:Form {
    readonly Color ink=Color.FromArgb(24,42,49),teal=Color.FromArgb(15,102,97),muted=Color.FromArgb(77,99,106);
    Label heading,tag,summary,note,matchTitle,folderLine,pathHint;
    Button apply,again,lang,open;
    CheckBox confirm;
    ListView rows;
    Panel band;
    Scan scan;
    bool busy;
    string T(string zh,string en){return AppCore.T(zh,en);}
    public Window() {
        Text="Find Steed   /   Blueprint Check";Font=new Font("Microsoft YaHei UI",10);BackColor=Color.White;
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);ClientSize=new Size(840,560);
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;
        tag=Caption(this,30,18,495,22,9,teal,true);
        heading=Caption(this,28,43,616,42,19,ink,true);
        lang=Action(this,689,26,122,36,false);
        band=new Panel{Left=30,Top=99,Width=780,Height=94,BackColor=Color.FromArgb(236,246,244)};Controls.Add(band);
        summary=Caption(band,15,9,744,36,14,ink,true);
        note=Caption(band,16,45,750,41,10,muted,false);
        matchTitle=Caption(this,30,209,766,26,10,ink,true);
        rows=new ListView{View=View.Details,Left=30,Top=241,Width=780,Height=153,FullRowSelect=true,HideSelection=false,BorderStyle=BorderStyle.FixedSingle,HeaderStyle=ColumnHeaderStyle.Nonclickable,ShowItemToolTips=true};
        rows.Columns.Add("",110); rows.Columns.Add("",380);rows.Columns.Add("",258); Controls.Add(rows);
        folderLine=Caption(this,30,403,777,25,9,muted,false);folderLine.AutoEllipsis=true;
        pathHint=Caption(this,30,432,780,32,9,muted,false);
        confirm=new CheckBox{Left=30,Top=432,Width=780,Height=36,ForeColor=ink,Visible=false};
        Controls.Add(confirm);
        again=Action(this,30,485,120,42,false);open=Action(this,163,485,136,42,false);
        apply=Action(this,523,485,287,42,true);
        apply.EnabledChanged+=delegate{
            apply.BackColor=apply.Enabled?teal:Color.FromArgb(233,239,239);
            apply.FlatAppearance.BorderColor=apply.Enabled?teal:Color.FromArgb(215,225,225);
        };
        confirm.CheckedChanged+=delegate{apply.Enabled=!busy && scan!=null && scan.CanBuild && confirm.Checked;};
        lang.Click+=delegate{AppCore.Chinese=!AppCore.Chinese;Reload();};
        again.Click+=delegate{Reload();};
        open.Click+=delegate{
            try{
                LocalFiles.RequireLocal(AppCore.Folder);
                string windows=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                Bin.Need(Path.IsPathRooted(windows) && AppCore.Folder.IndexOf('"')<0);
                var start=new ProcessStartInfo(Path.Combine(windows,"explorer.exe"),"\""+AppCore.Folder+"\""){
                    UseShellExecute=false,WorkingDirectory=windows};
                using(var explorer=Process.Start(start)){}
            }catch(Exception){ShowError(T("无法打开本地模组目录。","Could not open the local Mods folder."));}
        };
        apply.Click+=delegate{Run();};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){if(busy)e.Cancel=true;};
        Shown+=delegate{Reload();};
    }
    Label Caption(Control root,int x,int y,int w,int h,float size,Color color,bool bold){
        Label v=new Label{Left=x,Top=y,Width=w,Height=h,Font=new Font("Microsoft YaHei UI",size,bold?FontStyle.Bold:FontStyle.Regular),ForeColor=color,BackColor=Color.Transparent,UseMnemonic=false};root.Controls.Add(v);return v;
    }
    Button Action(Control root,int x,int y,int w,int h,bool primary){
        Button b=new Button{Left=x,Top=y,Width=w,Height=h,FlatStyle=FlatStyle.Flat,Cursor=Cursors.Hand,BackColor=primary?teal:Color.White,ForeColor=primary?Color.White:ink};
        b.FlatAppearance.BorderColor=primary?teal:Color.FromArgb(188,204,206);root.Controls.Add(b);return b;
    }
    void LockUI(){
        busy=true;UseWaitCursor=true;apply.Enabled=again.Enabled=lang.Enabled=open.Enabled=false;
        confirm.Checked=false;confirm.Visible=false;
    }
    void ShowError(string message){
        scan=null;confirm.Checked=false;confirm.Visible=false;apply.Enabled=false;
        band.BackColor=Color.FromArgb(255,239,235);
        summary.Text=T("操作未完成，请重新扫描","Action incomplete. Scan again.");
        note.Text=message;pathHint.Visible=true;pathHint.Text="";
    }
    async void Reload(){
        LockUI();
        scan=null;
        tag.Text="STEEDCHECK    1.3.2     /     FIND STEED";
        heading.Text=T("角色蓝图检查","Character blueprint check");
        lang.Text=T("English","简体中文");again.Text=T("重新扫描","Scan again");open.Text=T("打开模组目录","Open Mods");
        apply.Text=T("单向合并 · 不可逆","Merge permanently");
        confirm.Text=T("我确认替换 Find Steed 主包，不保留备份。合并包仅供个人使用。",
            "I agree to replace Find Steed without a backup and keep the merged file private.");
        pathHint.Visible=true;
        folderLine.Text=@"%LOCALAPPDATA%\Larian Studios\Baldur's Gate 3\Mods";
        pathHint.Text=T("只检查角色动画蓝图 Characters_Common.lsbc。扫描不会改动模组或存档。","Checks Characters_Common.lsbc only. Scanning leaves your mods and saves untouched.");
        summary.Text=T("正在检查模组…","Checking installed mods…");note.Text="";matchTitle.Text="";
        rows.Columns[0].Text=T("状态","Status");rows.Columns[1].Text=T("模组文件","Mod file");rows.Columns[2].Text=T("检查结果","Result");
        rows.Items.Clear();
        try{
            scan=await Task.Run(()=>AppCore.ScanInstalled());
            summary.Text=scan.Title;note.Text=scan.Message;
            if(scan.CanBuild){
                if(scan.PriorityTie)apply.Text=T("尝试合并 · 不可逆","Try merging (irreversible)");
                folderLine.Text=T("生成文件  ","Output  ")+AppCore.OutputName;
                pathHint.Visible=false;confirm.Visible=true;
            }else if(scan.Installed){
                pathHint.Text=T("请刷新模组管理器。","Refresh your mod manager.");
            }
            int failed=scan.Items.Count(i=>i.Unreadable);
            matchTitle.Text=String.Format(T("已扫描 {0} 个包    ·    包含目标蓝图 {1} 个    ·    读取失败 {2} 个","{0} packages checked    /    {1} matching    /    {2} unreadable"),scan.Count,scan.Items.Count-failed,failed);
            foreach(var x in scan.Items.OrderByDescending(i=>i.IsSteed).ThenByDescending(i=>i.Enabled)){
                string state=AppCore.State(x);
                if(scan.CanBuild && x==scan.Main)state=T("将替换","Replace");
                if(scan.CanBuild && x==scan.Partner)state=T("只读","Read only");
                var item=new ListViewItem(new[]{state,x.Name,x.Note});
                item.ToolTipText=x.Name+"   "+x.Module+"\n"+x.Note;
                item.ForeColor=x.Unreadable?Color.Maroon:x.Enabled==false?muted:ink;rows.Items.Add(item);
            }
            open.Enabled=Directory.Exists(AppCore.Folder);
            band.BackColor=!scan.Installed && (scan.CanBuild || scan.Partner!=null || scan.Items.Any(i=>i.Unreadable))?Color.FromArgb(255,245,223):Color.FromArgb(236,246,244);
        }catch(Exception ex){ShowError(ex.Message);}
        finally{again.Enabled=lang.Enabled=true;busy=false;UseWaitCursor=false;}
    }
    async void Run(){
        if(busy || scan==null || !scan.CanBuild || !confirm.Checked)return;
        var reviewed=scan;
        LockUI();summary.Text=T("正在校验文件…","Checking files…");note.Text="";
        try {
            await Task.Run(()=>AppCore.Change(reviewed));
        }catch(Exception ex){
            ShowError(ex.Message);
            again.Enabled=lang.Enabled=true;open.Enabled=Directory.Exists(AppCore.Folder);
            busy=false;UseWaitCursor=false;
            return;
        }
        Reload();
    }
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread]static int Main(string[] args) {
        if(args.Length==1 && args[0]=="--check"){
            try {var s=AppCore.ScanInstalled();
            Console.WriteLine(s.Report());return s.Count>0?0:2;}catch{return 3;}
        }
        if(args.Length!=0)return 2;
        SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Window());return 0;
    }
}
}
