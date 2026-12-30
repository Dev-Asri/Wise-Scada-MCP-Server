using System.Net;

namespace WiseScada;

internal static class Docs
{
    static readonly Regex BodyRx=new(@"<div id=""topic_content"">(.*?)<div id=""topic_footer""",RegexOptions.Singleline|RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly Regex StripNoiseRx=new(@"<script[\s\S]*?</script>|<style[\s\S]*?</style>",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly Regex BlockEndRx=new(@"</(?:p|li|tr|h[1-6]|div|br)>",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly Regex CellRx=new(@"<td[^>]*>",RegexOptions.IgnoreCase|RegexOptions.Compiled);
    static readonly Regex TagRx=new(@"<[^>]+>",RegexOptions.Compiled);

    static string DocsFolder(string home)
    {
        var roots=new List<string>();
        if(!string.IsNullOrWhiteSpace(home))roots.Add(home);
        string cur=AppDomain.CurrentDomain.BaseDirectory;
        for(int i=0;i<5&&!string.IsNullOrEmpty(cur);i++)
        {
            if(!roots.Contains(cur,StringComparer.OrdinalIgnoreCase))roots.Add(cur);
            cur=Path.GetDirectoryName(cur.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar));
        }
        foreach(string root in roots)
            foreach(string sub in Turkish ? new[]{"tr","en"} : new[]{"en","tr"})
            {
                string dir=Path.Combine(root,".help",sub);
                if(Directory.Exists(dir)&&Directory.EnumerateFiles(dir,"*.htm").Any())return dir;
            }
        return null;
    }

    static string ExtractText(string file)
    {
        string raw=File.ReadAllText(file,Utf);
        var m=BodyRx.Match(raw);
        string body=m.Success?m.Groups[1].Value:raw;
        body=StripNoiseRx.Replace(body,"");
        body=BlockEndRx.Replace(body,"\n");
        body=CellRx.Replace(body," | ");
        string plain=WebUtility.HtmlDecode(TagRx.Replace(body,""));
        var lines=plain.Split('\n').Select(l=>l.Trim())
            .Where(l=>l.Length>0&&!l.Contains("HelpNDoc"));
        return string.Join("\n",lines);
    }

    public static object Search(string home,string query,string topic,int limit)
    {
        string dir=DocsFolder(home);
        if(dir==null)return new{available=false,topics=Array.Empty<object>(),message=UiText("Help files not found (.help/tr or .help/en)")};
        var files=Directory.GetFiles(dir,"*.htm").OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToList();
        string reqTopic=(topic??"").Trim();
        if(reqTopic.Length>0)
        {
            string match=files.FirstOrDefault(f=>Path.GetFileNameWithoutExtension(f).Equals(reqTopic,StringComparison.OrdinalIgnoreCase))
                ??files.FirstOrDefault(f=>Path.GetFileNameWithoutExtension(f).IndexOf(reqTopic,StringComparison.OrdinalIgnoreCase)>=0);
            Require(match!=null,UiText("Documentation topic not found: ")+reqTopic);
            string text=ExtractText(match);
            bool truncated=text.Length>12000;
            return new{available=true,topic=Path.GetFileNameWithoutExtension(match),
                text=truncated?text.Substring(0,12000):text,truncated};
        }
        string q=(query??"").Trim();
        int cap=Math.Max(1,Math.Min(50,limit));
        if(q.Length==0)
            return new{available=true,total=files.Count,shown=Math.Min(cap,files.Count),
                topics=files.Take(cap).Select(f=>Path.GetFileNameWithoutExtension(f)).ToList()};
        var terms=q.Split(new[]{' ',',',';'},StringSplitOptions.RemoveEmptyEntries);
        var hits=new List<(int score,string name,string snippet)>();
        foreach(string file in files)
        {
            string name=Path.GetFileNameWithoutExtension(file);
            string text=ExtractText(file);
            int score=0;
            foreach(string term in terms)
            {
                if(name.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)score+=10;
                int idx=text.IndexOf(term,StringComparison.OrdinalIgnoreCase);
                if(idx>=0)score+=3;
            }
            if(score==0)continue;
            int pos=terms.Select(t=>text.IndexOf(t,StringComparison.OrdinalIgnoreCase)).Where(i=>i>=0).DefaultIfEmpty(0).Min();
            int start=Math.Max(0,pos-80);
            int len=Math.Min(320,text.Length-start);
            string snippet=text.Substring(start,len).Replace("\n"," ");
            hits.Add((score,name,snippet));
        }
        var top=hits.OrderByDescending(h=>h.score).ThenBy(h=>h.name,StringComparer.OrdinalIgnoreCase).Take(cap)
            .Select(h=>new{topic=h.name,score=h.score,snippet=h.snippet}).ToList();
        return new{available=true,query=q,total=hits.Count,shown=top.Count,results=top};
    }
}
