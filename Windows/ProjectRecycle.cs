using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DogSC {
    partial class Studio {
        Action<string,IntPtr> recycleFolder=ProjectRecycle.Send;

        static bool SamePath(string a,string b) {
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'),Path.GetFullPath(b).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
        }
        void RecycleProject(string rootFolder,string directory,Window owner=null) {
            var item=new DirectoryInfo(directory);
            if(item.Parent==null || !SamePath(item.Parent.FullName,rootFolder) || !item.Exists ||
                (item.Attributes & FileAttributes.ReparsePoint)!=0 ||
                !File.Exists(Path.Combine(item.FullName,"edit.dogscwin")) ||
                !File.Exists(Path.Combine(item.FullName,"screen.mp4")))
                throw new IOException("工程目录已变化，请重新打开项目库。");
            if(media!=null && SamePath(Folder,item.FullName))
                throw new IOException("请先关闭正在编辑的工程，再从录制条打开项目库。");
            recycleFolder(item.FullName,new WindowInteropHelper(owner??win).Handle);
            if(recent!=null && SamePath(Path.GetDirectoryName(recent.PathName),item.FullName)) {
                recent=null; QuickState();
            }
        }
    }

    // Keep the shell's recycle and undo semantics. There is no permanent-delete fallback.
    static class ProjectRecycle {
        [ComImport,Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileOperation {
            void Advise(); void Unadvise();
            void SetOperationFlags(uint flags);
            void SetProgressMessage(); void SetProgressDialog(); void SetProperties();
            void SetOwnerWindow(IntPtr window);
            void ApplyPropertiesToItem(); void ApplyPropertiesToItems();
            void RenameItem(); void RenameItems(); void MoveItem(); void MoveItems();
            void CopyItem(); void CopyItems();
            void DeleteItem([MarshalAs(UnmanagedType.Interface)]IShellItem item,IntPtr progress);
            void DeleteItems(); void NewItem();
            void PerformOperations();
            void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)]out bool aborted);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,PreserveSig=false)]
        static extern void SHCreateItemFromParsingName(string path,IntPtr context,ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)]out IShellItem item);
        [ComImport,Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem {}

        public static void Send(string directory,IntPtr owner) {
            if(new DriveInfo(Path.GetPathRoot(directory)).DriveType!=DriveType.Fixed)
                throw new IOException("仅支持本地固定磁盘的回收站。");
            var op=(IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09")));
            IShellItem item=null;
            try {
                var iid=typeof(IShellItem).GUID;
                SHCreateItemFromParsingName(directory,IntPtr.Zero,ref iid,out item);
                op.SetOwnerWindow(owner);
                const uint recycleOnDelete=0x80000,addUndo=0x20000000,warnPermanent=0x4000,noConfirm=0x10;
                op.SetOperationFlags(recycleOnDelete|addUndo|warnPermanent|noConfirm);
                op.DeleteItem(item,IntPtr.Zero);
                op.PerformOperations();
                bool aborted;
                op.GetAnyOperationsAborted(out aborted);
                if(aborted || Directory.Exists(directory)) throw new IOException("工程未移入回收站。");
            } finally {
                if(item!=null) Marshal.ReleaseComObject(item);
                Marshal.ReleaseComObject(op);
            }
        }
    }
}
