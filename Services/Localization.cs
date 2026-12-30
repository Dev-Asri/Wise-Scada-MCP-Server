namespace WiseScada;

internal static partial class Common
{
    static readonly Lazy<Dictionary<string,string>> TurkishStrings=new(() =>
    {
        using var reader=new StreamReader(typeof(Common).Assembly.GetManifestResourceStream("Turkish.json"),Utf);
        return JsonConvert.DeserializeObject<Dictionary<string,string>>(reader.ReadToEnd());
    });

    internal static bool Turkish { get; set; }

    internal static string UiText(string text,params object[] args)=>Localized(!Turkish,text,args);

    internal static string Localized(bool english,string text,params object[] args)
    {
        string format=!english && TurkishStrings.Value.TryGetValue(text,out var translated)?translated:text;
        return args.Length==0?format:string.Format(CultureInfo.CurrentCulture,format,args);
    }

    internal static bool SavedTurkish(string state)
    {
        try
        {
            string path=Path.Combine(state,"preferences.json");
            return File.Exists(path) && (int?)Parse(File.ReadAllText(path))["language"]==0;
        }
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
        catch(JsonException){return false;}
    }
}
