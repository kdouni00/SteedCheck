using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
namespace SteedBuilder {
internal class Window:Form {
    readonly Color ink=Color.FromArgb(24,42,49),teal=Color.FromArgb(15,102,97),muted=Color.FromArgb(77,99,106);
    Label heading,tag,summary,note,matchTitle,folderLine,pathHint;
    Button apply,again,lang,open;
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
        again=Action(this,30,485,120,42,false);open=Action(this,163,485,136,42,false);
        apply=Action(this,523,485,287,42,true);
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
            }catch(Exception){MessageBox.Show(this,T("无法打开本地模组目录。","Could not open the local Mods folder."));}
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
    }
    async void Reload(){
        LockUI();
        scan=null;
        tag.Text="STEEDCHECK    1.3.1     /     FIND STEED";
        heading.Text=T("角色蓝图检查","Character blueprint check");
        lang.Text=T("English","简体中文");again.Text=T("重新扫描","Scan again");open.Text=T("打开模组目录","Open Mods");
        apply.Text=T("单向合并 · 不可逆","Merge permanently");
        folderLine.Text=@"%LOCALAPPDATA%\Larian Studios\Baldur's Gate 3\Mods";
        pathHint.Text=T("只检查角色动画蓝图 Characters_Common.lsbc。扫描不会改动模组或存档。","Checks Characters_Common.lsbc only. Scanning leaves your mods and saves untouched.");
        summary.Text=T("正在检查模组…","Checking installed mods…");note.Text="";matchTitle.Text="";
        rows.Columns[0].Text=T("状态","Status");rows.Columns[1].Text=T("模组文件","Mod file");rows.Columns[2].Text=T("检查结果","Result");
        rows.Items.Clear();
        try{
            scan=await Task.Run(()=>AppCore.ScanInstalled());
            summary.Text=scan.Title;note.Text=scan.Message;
            int failed=scan.Items.Count(i=>i.Unreadable);
            matchTitle.Text=String.Format(T("已扫描 {0} 个包    ·    包含目标蓝图 {1} 个    ·    读取失败 {2} 个","{0} packages checked    /    {1} matching    /    {2} unreadable"),scan.Count,scan.Items.Count-failed,failed);
            foreach(var x in scan.Items.OrderByDescending(i=>i.IsSteed).ThenByDescending(i=>i.Enabled)){
                var item=new ListViewItem(new[]{AppCore.State(x),x.Name,x.Note});
                item.ToolTipText=x.Name+"   "+x.Module+"\n"+x.Note;
                item.ForeColor=x.Unreadable?Color.Maroon:x.Enabled==false?muted:ink;rows.Items.Add(item);
            }
            apply.Enabled=scan.CanBuild;open.Enabled=Directory.Exists(AppCore.Folder);
            band.BackColor=(scan.CanBuild || scan.Partner!=null || scan.Items.Any(i=>i.Unreadable))?Color.FromArgb(255,245,223):Color.FromArgb(236,246,244);
        }catch(Exception ex){scan=null;apply.Enabled=false;summary.Text=T("检查未完成","Unable to scan");note.Text=ex.Message;}
        finally{again.Enabled=lang.Enabled=true;busy=false;UseWaitCursor=false;}
    }
    async void Run(){
        if(busy || scan==null || !scan.CanBuild)return;
        string text=T("此操作不可逆。将替换并重命名寻获坐骑主包，不保留备份。恢复原版需移除兼容版，再从 Nexus Mods 下载并安装原版。",
            "This is irreversible. The Find Steed package will be replaced and renamed without a backup. To get the original, remove the Compatible Version and reinstall from Nexus Mods.");
        text+="\n\n"+T("只读输入  ","Read only  ")+scan.Partner.Name;
        text+="\n"+T("原主包  ","Replace  ")+scan.Main.Name+"\n"+T("生成  ","Create  ")+AppCore.OutputName;
        text+="\n\n"+T("仅供本机使用，请勿分发合并包。继续合并？","Keep the merged package private. Continue?");
        if(MessageBox.Show(this,text,Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        LockUI();summary.Text=T("正在校验文件…","Checking files…");
        try {
            await Task.Run(()=>AppCore.Change(scan));
            MessageBox.Show(this,T("已生成 Compatible Version。请刷新模组管理器。","Compatible Version created. Refresh your mod manager."),Text);
        }catch(Exception ex){MessageBox.Show(this,ex.Message,Text,MessageBoxButtons.OK,MessageBoxIcon.Warning);}
        finally{busy=false;Reload();}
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
