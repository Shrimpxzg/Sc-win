using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace DogSC {
    partial class Studio {
        readonly DispatcherTimer saveDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
        Task pendingWrite;
        long saveRevision;

        void ScheduleSave() {
            dirty=true;
            saveRevision++;
            saveDelay.Stop();
            saveDelay.Start();
            Text("SaveState",Loc.T("未保存 · Ctrl+S"));
        }

        async void AutoSave() {
            if(pendingWrite!=null || busy) return;
            saveDelay.Stop();
            if(!dirty || project==null) return;
            long revision=saveRevision;
            Task write=null;
            try {
                // Snapshot the mutable model on its owner thread. Only disk I/O runs on the worker.
                var path=EditPath;
                var snapshot=Project.Json().Serialize(project);
                pendingWrite=write=Task.Run(()=>Project.WriteSnapshot(path,snapshot));
                await write;
                if(revision!=saveRevision) return;
                dirty=false;
                Text("SaveState",Loc.T("已保存"));
            } catch(Exception ex) {
                if(revision!=saveRevision) return;
                Text("SaveState",Loc.English?"Save failed · Ctrl+S":"保存失败 · Ctrl+S 重试");
                Status("自动保存失败："+ex.Message);
            } finally {
                if(pendingWrite==write) pendingWrite=null;
            }
        }
    }
}
