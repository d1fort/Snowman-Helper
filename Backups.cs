using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;

sealed class Backups {
    static readonly string[] Names={"settings.json","tactics.json","window.txt","Turbo","TurboSessions"};
    internal readonly string Root,Folder;
    internal Backups(string root){Root=root;Folder=Path.Combine(root,"Backups");}
    internal static Backups Local(){return new Backups(Path.GetDirectoryName(Options.FilePath));}
    static void Regular(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("Ссылки в папке данных не поддерживаются.");
    }
    static IEnumerable<string> Files(string root){
        Regular(root);
        foreach(var name in Names){
            string p=Path.Combine(root,name);
            if(name.EndsWith("Turbo")||name=="TurboSessions"){
                if(!Directory.Exists(p))continue;
                Regular(p);
                foreach(var file in Directory.GetFiles(p,"*.json").OrderBy(x=>x,StringComparer.Ordinal)){
                    Regular(file);yield return Path.Combine(name,Path.GetFileName(file));
                }
            }else if(File.Exists(p)){Regular(p);yield return name;}
        }
    }
    static string CopyData(string from,string to){
        var hashes=new List<string>();
        using(var sha=SHA256.Create())foreach(var name in Files(from)){
            string src=Path.Combine(from,name);
            if(to!=null){
                string target=Path.Combine(to,name);
                Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(src,target);
                src=target;
            }
            using(var input=File.OpenRead(src))hashes.Add(name+" "+Convert.ToBase64String(sha.ComputeHash(input)));
        }
        return string.Join("\n",hashes);
    }
    internal string[] All(){
        if(!Directory.Exists(Folder))return new string[0];
        Regular(Folder);
        return Directory.GetDirectories(Folder).Where(x=>File.Exists(Path.Combine(x,"manifest.txt"))).Select(Path.GetFileName).OrderByDescending(x=>x).ToArray();
    }
    internal string Create(string type){
        Directory.CreateDirectory(Folder);Regular(Folder);
        string name=DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff")+"  "+type;
        string path=Path.Combine(Folder,name);
        Directory.CreateDirectory(path);
        var manifest=CopyData(Root,path);
        if(manifest=="")throw new IOException("Пока нет данных для копирования.");
        File.WriteAllText(Path.Combine(path,"manifest.txt"),manifest);return name;
    }
    internal void Daily(){
        if(!Directory.Exists(Root)||!Files(Root).Any())return;
        string day=DateTime.Now.ToString("yyyy-MM-dd");
        if(!All().Any(n=>n.StartsWith(day)&&n.EndsWith("Авто")))Create("Авто");
    }
    internal void Restore(string name){
        if(!All().Contains(name))throw new IOException("Копия не найдена.");
        var source=Path.Combine(Folder,name);Regular(source);
        string stage=Path.Combine(Folder,"stage-"+Guid.NewGuid().ToString("N"));
        var hash=CopyData(source,stage);
        if(hash==""||hash!=File.ReadAllText(Path.Combine(source,"manifest.txt")))throw new IOException("Копия повреждена. Данные сохранены без изменений.");
        string old=Path.Combine(Folder,DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff")+"  До восстановления");
        Directory.CreateDirectory(old);
        var moves=new Stack<Action>();
        Action<string,string> move=(a,b)=>{
            if(Directory.Exists(a)){Directory.Move(a,b);moves.Push(()=>Directory.Move(b,a));}
            else if(File.Exists(a)){File.Move(a,b);moves.Push(()=>File.Move(b,a));}
        };
        try{
            var previous=CopyData(Root,null);
            foreach(string part in Names){
                string p=Path.Combine(Root,part);
                move(p,Path.Combine(old,part));move(Path.Combine(stage,part),p);
            }
            if(previous!="")File.WriteAllText(Path.Combine(old,"manifest.txt"),previous);
        }catch{while(moves.Count>0)moves.Pop()();throw;}
        try{Directory.Delete(stage);}catch(IOException){}
    }
}
sealed partial class Dashboard {
    internal bool Reload;
    internal static string BackupError="";
    void ManageCopies(){
        var store=Backups.Local();
        using(var f=new Form{Text="Резервные копии",BackColor=bg,ForeColor=ForeColor,Font=Font,ClientSize=new Size(570,362),StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false}){
            L(f,"Тактики, настройки, положение окна, журнал и сессии. Автокопия создаётся при первом запуске за день, если есть данные.",16,15,538,56);
            var list=Add(f,new ListBox(),16,77,538,175);list.BorderStyle=BorderStyle.None;
            Action fill=()=>{list.Items.Clear();list.Items.AddRange(store.All());if(list.Items.Count>0)list.SelectedIndex=0;};
            fill();
            L(f,BackupError!=""?BackupError:@"Копии хранятся в %LocalAppData%\\SnowmanHelper\\Backups",16,257,540,40).ForeColor=mint;
            B(f,"Создать копию",16,303,161,()=>{
                opt.Save();store.Create("Вручную");fill();
            });
            B(f,"Открыть папку",185,303,157,()=>{Directory.CreateDirectory(store.Folder);System.Diagnostics.Process.Start("explorer.exe","\""+store.Folder+"\"");});
            B(f,"Восстановить",350,303,204,()=>{
                if(list.SelectedItem==null)return;
                if(MessageBox.Show(f,"Заменить текущие данные копией «"+list.SelectedItem+"»? Закрой другие экземпляры помощника. Текущие файлы сохранятся отдельно, помощник перезапустится.","Восстановление",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
                store.Restore((string)list.SelectedItem);Reload=true;f.Close();
            });
            f.ShowDialog(this);
        }
        if(Reload)Close();
    }
}
