using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace DogSC {
    // An optional whole-video cache. All file IO runs on the export worker.
    static class RenderCache {
        const int RenderVersion=2;
        static string Digest(string path,Stream copy,CancellationToken cancel) {
            using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.SequentialScan))
            using(var sha=new SHA256Cng()) {
                var buffer=new byte[128*1024];
                int count;
                while((count=input.Read(buffer,0,buffer.Length))>0) {
                    cancel.ThrowIfCancellationRequested();
                    sha.TransformBlock(buffer,0,count,null,0);
                    if(copy!=null) copy.Write(buffer,0,count);
                }
                sha.TransformFinalBlock(buffer,0,0);
                return BitConverter.ToString(sha.Hash);
            }
        }
        internal static string Key(Media media,Project p,bool hevc,bool hardware,CancellationToken cancel) {
            string folder=Path.GetDirectoryName(media.PathName);
            var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase){media.PathName};
            foreach(var c in p.Clips) {
                var asset=p.Find(c.Start);
                if(asset!=null) files.Add(Path.Combine(folder,asset.File));
            }
            foreach(var l in p.Layers)
                if(!l.Hidden && (l.Kind=="image" || l.Kind=="video" || (l.Sound && !p.Mute)))
                    files.Add(Path.Combine(folder,l.File));
            if(p.Wallpaper!=null) files.Add(Path.Combine(folder,p.Wallpaper));
            string cursor=Path.Combine(folder,"cursor.jsonl");
            if(File.Exists(cursor)) files.Add(cursor);
            var inputs=files.OrderBy(f=>f,StringComparer.OrdinalIgnoreCase)
                .Select(f=>new {name=Path.GetFileName(f), hash=Digest(f,null,cancel)}).ToArray();
            string data=Project.Json().Serialize(new {version=RenderVersion,hevc,hardware,project=p,inputs});
            using(var sha=new SHA256Cng())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(data))).Replace("-","");
        }
        static bool Copy(string from,string to,bool restore,CancellationToken cancel) {
            string part=to+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                string expected=restore?File.ReadAllText(from+".sha256"):null;
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                string digest;
                using(var output=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    digest=Digest(from,output,cancel);
                if(restore && digest!=expected) return false;
                cancel.ThrowIfCancellationRequested();
                Media.Publish(part,to);
                if(!restore) File.WriteAllText(to+".sha256",digest);
                return true;
            } finally {
                if(File.Exists(part)) File.Delete(part);
            }
        }
        public static string Export(string folder,Media media,Project p,string path,bool hevc,bool hardware,CancellationToken cancel,Action<double> progress) {
            string cache=null;
            if(folder!=null) {
                try {
                    cache=Path.Combine(folder,Key(media,p,hevc,hardware,cancel)+".mp4");
                    if(File.Exists(cache) && Copy(cache,path,true,cancel)) return "已复用缓存成片";
                } catch(IOException) { }
                catch(UnauthorizedAccessException) { }
            }
            string encoder=media.Export(p,path,hevc,false,hardware,cancel,progress);
            if(hardware && encoder==null) return "硬件编码不可用，已用软件编码导出";
            if(cache!=null) {
                // The destination is already committed. Cancelling the cache write keeps it.
                try { Copy(path,cache,false,cancel); }
                catch(IOException) { }
                catch(UnauthorizedAccessException) { }
                catch(OperationCanceledException) { }
            }
            return encoder==null?"导出完成":"导出完成（"+encoder+"）";
        }
    }
}
