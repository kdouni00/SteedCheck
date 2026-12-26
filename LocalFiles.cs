using System;
using System.IO;
using System.Text;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace SteedBuilder {
// Windows x64. Keep the original and staged file handles exclusive until commit.
// No operation ever replaces an existing destination or removes a file by name.
internal static class LocalFiles {
    const uint Read=0x80000000,Write=0x40000000,Delete=0x10000;
    const uint OpenExisting=3,CreateNew=1,NoFollow=0x200000,DirectoryHandle=0x2000000;
    const int RenameInfo=3,DispositionInfo=4;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,FileShare share,IntPtr security,uint create,uint attributes,IntPtr template);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,StringBuilder name,uint length,uint flags);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool GetFileInformationByHandle(SafeFileHandle file,out FileInfoData data);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle file,int type,byte[] buffer,uint size);
    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoData {
        internal FileAttributes Attr;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Written;
        internal uint Volume,SizeHigh,SizeLow,Links,IdHigh,IdLow;
    }
    static void Error(){throw new Win32Exception(Marshal.GetLastWin32Error());}
    internal static void RequireLocal(string path){
        string root=Path.GetPathRoot(path);
        Bin.Need(Path.IsPathRooted(path) && root.Length==3 && root[1]==':' &&
            path.IndexOf(':',2)<0 && new DriveInfo(root).DriveType==DriveType.Fixed);
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
            if((d.Attributes&FileAttributes.ReparsePoint)!=0)
                throw new IOException(AppCore.T("不支持重定向的目录。","Redirected directories are unsupported."));
    }
    internal static bool SingleWritableName(SafeFileHandle handle){
        FileInfoData info;
        if(!GetFileInformationByHandle(handle,out info))Error();
        return (info.Attr&(FileAttributes.ReadOnly|FileAttributes.ReparsePoint))==0 && info.Links==1;
    }
    static SafeFileHandle Open(string name,uint access,FileShare share,bool create,bool folder){
        string path=Path.GetFullPath(name);
        Bin.Need(path.Length>=3 && path[1]==':' && path.IndexOf(':',2)<0);
        var handle=CreateFileW(path,access,share,IntPtr.Zero,create?CreateNew:OpenExisting,
            NoFollow|(folder?DirectoryHandle:0),IntPtr.Zero);
        if(handle.IsInvalid)Error();
        try{
            FileInfoData info;
            if(!GetFileInformationByHandle(handle,out info))Error();
            Bin.Need((info.Attr&FileAttributes.ReparsePoint)==0 && ((info.Attr&FileAttributes.Directory)!=0)==folder);
            if((access&Delete)!=0 && !SingleWritableName(handle))
                throw new IOException(AppCore.T("文件只读或有多个硬链接，未作更改。","Read-only file or multiple hard links. No changes made."));
            var actual=new StringBuilder(1024);
            uint n=GetFinalPathNameByHandleW(handle,actual,(uint)actual.Capacity,0);
            if(n==0)Error();
            Bin.Need(n<actual.Capacity && String.Equals(actual.ToString(),@"\\?\"+path,StringComparison.OrdinalIgnoreCase));
            return handle;
        }catch{
            try{if(create)RemoveOnClose(handle);}finally{handle.Dispose();}
            throw;
        }
    }
    internal static SafeFileHandle LockDirectory(string folder){
        RequireLocal(folder);
        return Open(folder,0,FileShare.ReadWrite,false,true);
    }
    static FileStream StreamFor(SafeFileHandle h,FileAccess access){
        try{return new FileStream(h,access);}
        catch{h.Dispose();throw;}
    }
    internal static FileStream OpenRead(string path){
        return StreamFor(Open(path,Read,FileShare.Read,false,false),FileAccess.Read);
    }
    internal static byte[] Contents(Stream stream,int max){
        long n=stream.Length;
        Bin.Need(n>0 && n<=max);
        stream.Position=0;
        byte[] b=new byte[(int)n];int at=0;
        while(at<b.Length){int got=stream.Read(b,at,b.Length-at);Bin.Need(got>0);at+=got;}
        Bin.Need(stream.Length==n);
        return b;
    }
    static void RemoveOnClose(SafeFileHandle file){
        if(!SetFileInformationByHandle(file,DispositionInfo,new byte[]{1},1))Error();
    }
    static void Publish(SafeFileHandle file,string path){
        // FILE_RENAME_INFO on x64. ReplaceIfExists is false, RootDirectory is NULL.
        Bin.Need(IntPtr.Size==8 && Path.GetFileName(path)==AppCore.OutputName);
        var name=new UnicodeEncoding(false,false,true).GetBytes(Path.GetFullPath(path));
        byte[] data=new byte[24+name.Length];
        Bin.Set(data,16,name.Length);
        Buffer.BlockCopy(name,0,data,20,name.Length);
        if(!SetFileInformationByHandle(file,RenameInfo,data,(uint)data.Length))Error();
    }
    internal static void Commit(Scan scan,Action beforePublish) {
        string main=scan.Main.Path,folder=Path.GetFullPath(scan.Folder);
        Bin.Need(String.Equals(Path.GetDirectoryName(main),folder,StringComparison.OrdinalIgnoreCase)
            && String.Equals(Path.GetExtension(main),".pak",StringComparison.OrdinalIgnoreCase));
        string target=Path.Combine(folder,AppCore.OutputName);
        string temp=Path.Combine(folder,"SteedCheck-"+Guid.NewGuid().ToString("N")+".tmp");
        using(var input=StreamFor(Open(main,Read|Delete,FileShare.None,false,false),FileAccess.Read)){
            var pak=new Pak(input);
            Bin.Need(Bin.Hash(pak.Data)==scan.Main.PackageStamp);
            using(var stage=StreamFor(Open(temp,Read|Write|Delete,FileShare.None,true,false),FileAccess.ReadWrite)){
                bool published=false;
                try{
                    pak.Save(stage,scan.Output,scan.Priority,scan.Main.PackageStamp);
                    beforePublish();
                    Bin.Need(SingleWritableName(input.SafeFileHandle) && SingleWritableName(stage.SafeFileHandle));
                    Publish(stage.SafeFileHandle,target);
                    // The verified output exists before the original is retired.
                    RemoveOnClose(input.SafeFileHandle);
                    published=true;
                }finally{
                    if(!published)RemoveOnClose(stage.SafeFileHandle);
                }
            }
        }
    }
}
}
