#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ModConfigEnhance;
internal static partial class Loc
{
    internal static string BackupPath(string file)
    {
        var home=Path.Combine(LanguageDirectory,"_backup");
        Directory.CreateDirectory(home);
        return Path.Combine(home,Path.GetFileName(file));
    }

    internal static List<string> WritableLayers(LanguageFile group) =>
        group.Paths.Where(IsPersonalLanguage).Where(p=>!LanguagePackFiles.IsPackFile(p,LanguagePackFiles.PackKeys(RootDirectory))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    internal static string DictionaryText(LanguageFile group)
    {
        var terms=new HashSet<string>(Terms.Select(t=>t.Key),StringComparer.Ordinal);
        var result=new StringBuilder("// display: "+group.DisplayOrStem+"\n");
        foreach(var pair in group.Entries)
            result.Append(Escape((terms.Contains(pair.Key)?KeyPrefix:"")+pair.Key)).Append('=').Append(Escape(pair.Value)).Append('\n');
        foreach(var rule in group.Regexes)
            result.Append(RegexPrefix).Append(Escape("\""+rule.Pattern+"\"")).Append('=').Append(Escape("\""+rule.Replacement+"\"")).Append('\n');
        return result.ToString();
    }

    internal sealed class MergePlan
    {
        internal readonly Dictionary<string,List<(string File,string Value)>> Options=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,string> Values=new(StringComparer.Ordinal);
        internal readonly Dictionary<string,int> Counts=new(StringComparer.OrdinalIgnoreCase);
        internal readonly List<string> Conflicts=new();
        internal int Duplicates,Added;
        private readonly Dictionary<string,string> paired=new(StringComparer.Ordinal);
        private readonly Dictionary<string,byte[]> originals=new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string Text,string? Key)> rows=new();
        private readonly HashSet<string> layers=new(StringComparer.OrdinalIgnoreCase);
        private readonly string target,groupKey;
        private readonly bool hadBase;
        internal MergePlan(LanguageFile group,ICollection<string> chosen)
        {
            groupKey=group.Key;
            target=Path.Combine(LanguageDirectory,groupKey+".txt");
            hadBase=File.Exists(target);
            var all=WritableLayers(group);
            if(hadBase && !all.Contains(target,StringComparer.OrdinalIgnoreCase)) throw new IOException(target);
            foreach(string file in all)
            {
                var input=ReadEditingFile(file);
                originals.Add(file,input.Original);
                Counts[file]=0;
                bool include=chosen.Contains(file)||string.Equals(file,target,StringComparison.OrdinalIgnoreCase);
                if(include) layers.Add(file);
                foreach(var line in input.Lines)
                {
                    string raw=line.Groups[1].Value, text=raw;
                    if(text.Length==0||text.StartsWith("//")||text.StartsWith("#"))
                    {
                        if(include) rows.Add((raw,null));
                        continue;
                    }
                    int sep=FindUnescapedEquals(text);
                    if(sep<=0) throw new InvalidDataException(Path.GetFileName(file)+" · "+text);
                    string key=Unescape(text.Substring(0,sep)).Trim(),value=Unescape(text.Substring(sep+1));
                    if(key.Length==0 || string.IsNullOrWhiteSpace(value))
                    {
                        if(include)rows.Add((raw,null));
                        continue;
                    }
                    Counts[file]++;
                    if(!include)continue;
                    if(IsRegexKey(key)) {rows.Add((raw,null)); continue;}
                    if(TryStripTermPrefix(key,out var id))key=id;
                    if(!Options.TryGetValue(key,out var options))
                    {
                        Options[key]=options=new();
                        rows.Add((text.Substring(0,sep+1),key));
                    }
                    if(options.Any(o=>o.Value==value))Duplicates++;
                    else options.Add((Path.GetFileName(file),value));
                }
            }
            // Only pair names for a known plugin, never merge arbitrary strings containing spaces.
            foreach(var names in NamePairs())
            {
                void Supply(string source,string missing)
                {
                    if(!Options.TryGetValue(source,out var list)||Options.ContainsKey(missing)||group.Entries.ContainsKey(missing))return;
                    Options[missing]=new(list);
                    rows.Add((Escape(missing)+"=",missing));
                    paired[missing]=source;
                }
                Supply(names.Raw,names.Label);Supply(names.Label,names.Raw);
            }
            foreach(var pair in Options)
            {
                var list=pair.Value;
                if(paired.ContainsKey(pair.Key)||!list.Any(o=>string.Equals(o.File,Path.GetFileName(target),StringComparison.OrdinalIgnoreCase)))Added++;
                if(list.Count>1&&!paired.ContainsKey(pair.Key))Conflicts.Add(pair.Key);
                Values[pair.Key]=group.Entries.TryGetValue(pair.Key,out var active) && list.Any(o=>o.Value==active)
                    ? active : list[list.Count-1].Value;
            }
        }
        internal void Prefer(int mode,LanguageFile group)
        {
            foreach(var key in Conflicts)
            {
                var list=Options[key];
                Values[key]=mode==0 && group.Entries.TryGetValue(key,out var current) && list.Any(o=>o.Value==current)
                    ? current : mode==1?list[0].Value:list[list.Count-1].Value;
            }
        }
        internal void Commit()
        {
            var before=ParseGroup(groupKey);
            if(!originals.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(WritableLayers(before)) ||
                originals.Any(p=>!ReadEditingFile(p.Key).Original.SequenceEqual(p.Value)))
                throw Changed();
            if(layers.Count==0)return;
            var text=new StringBuilder();
            foreach(var row in rows)
            {
                text.Append(row.Text);
                if(row.Key!=null)text.Append(Escape(Values[paired.TryGetValue(row.Key,out var original)?original:row.Key]));
                text.Append('\n');
            }
            byte[] result=new UTF8Encoding(false).GetBytes(text.ToString());
            if(layers.Count==1 && originals.TryGetValue(target,out var same) && same.SequenceEqual(result))return;
            string backup=Path.Combine(LanguageDirectory,"_archive",groupKey,DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));
            Directory.CreateDirectory(backup);
            foreach(var file in layers)File.Copy(file,Path.Combine(backup,Path.GetFileName(file)));
            File.WriteAllBytes(Path.Combine(backup,"result.bin"),result);
            var moved=new List<string>();
            try
            {
                ReplaceBytes(target,result);
                foreach(string file in layers.Where(p=>!StringComparer.OrdinalIgnoreCase.Equals(p,target)))
                {
                    if(!ReadEditingFile(file).Original.SequenceEqual(originals[file]))throw Changed();
                    File.Delete(file);moved.Add(file);
                }
                var after=ParseGroup(groupKey);
                if(before.Entries.Any(p=>!after.Entries.TryGetValue(p.Key,out var actual) ||
                    (actual!=p.Value && (!Conflicts.Contains(p.Key)||actual!=Values[p.Key]))) ||
                    Conflicts.Any(k=>after.Entries.TryGetValue(k,out var v)&&v!=Values[k]&&Options[k].Any(o=>o.Value==v)) ||
                    !before.Regexes.Select(r=>(r.Pattern.ToString(),r.Replacement)).SequenceEqual(after.Regexes.Select(r=>(r.Pattern.ToString(),r.Replacement))))
                    throw new IOException(T("A remaining layer changes the result. Select all layers.","其他分包会改变结果，请勾选全部分包。","其他分包會改變結果，請勾選全部分包。"));
                ReloadTools();
                File.WriteAllText(Path.Combine(backup,"complete"),groupKey);
            }
            catch
            {
                if(hadBase)ReplaceBytes(target,originals[target]);else if(File.Exists(target))File.Delete(target);
                foreach(string path in moved)if(!File.Exists(path))File.WriteAllBytes(path,originals[path]);
                ReloadTools(); throw;
            }
        }
    }
    private static IOException Changed()=>new(T("Files changed. Refresh first.","文件已变化，请刷新后重试。","檔案已變更，請重新整理。"));
    private static void ReplaceBytes(string target,byte[] data)
    {
        string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
        File.WriteAllBytes(temp,data);
        if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
    }
    internal static string? LastArchive(string key)
    {
        string dir=Path.Combine(LanguageDirectory,"_archive",key);
        return !Directory.Exists(dir)?null:Directory.GetDirectories(dir).Where(p=>File.Exists(Path.Combine(p,"complete"))).OrderByDescending(p=>p,StringComparer.Ordinal).FirstOrDefault();
    }
    internal static void UndoMerge(string key)
    {
        string dir=LastArchive(key)??throw Changed();
        string target=Path.Combine(LanguageDirectory,key+".txt");
        var merged=File.ReadAllBytes(Path.Combine(dir,"result.bin"));
        if(!File.Exists(target)||!ReadEditingFile(target).Original.SequenceEqual(merged))throw Changed();
        var restored=new List<string>();
        var files=Directory.GetFiles(dir,"*.txt").ToDictionary(p=>Path.Combine(LanguageDirectory,Path.GetFileName(p)),p=>p,StringComparer.OrdinalIgnoreCase);
        if(files.Keys.Any(p=>!StringComparer.OrdinalIgnoreCase.Equals(p,target)&&File.Exists(p)))throw Changed();
        try
        {
            foreach(var item in files){ReplaceBytes(item.Key,File.ReadAllBytes(item.Value));restored.Add(item.Key);}
            if(!files.ContainsKey(target))File.Delete(target);
            ReloadTools();
            File.Move(Path.Combine(dir,"complete"),Path.Combine(dir,"restored"));
        }
        catch
        {
            foreach(var item in restored)if(!StringComparer.OrdinalIgnoreCase.Equals(item,target))File.Delete(item);
            ReplaceBytes(target,merged);ReloadTools();throw;
        }
    }
    internal static void ReloadTools()
    {
        InvalidateEditingTranslations();
        var result=Apply(Plugin.LanguageFile.Value??"",notify:false,refresh:true);
        if(!result.Success)throw new IOException(result.Message);
    }
}
