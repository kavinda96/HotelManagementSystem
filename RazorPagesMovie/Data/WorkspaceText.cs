using System.Text.Json;

namespace RazorPagesMovie.Data;

// Request scoped. Only UI literals are looked up. Dates, prices and form values
// continue to use the application's existing parsing and formatting conventions.
public sealed class WorkspaceText(RazorPagesMovieContext db,IConfiguration config)
{
    static readonly Dictionary<string,string> Sinhala=ReadResource();
    static Dictionary<string,string> ReadResource()
    {
        using var stream=typeof(WorkspaceText).Assembly.GetManifestResourceStream("Keeper.Sinhala")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
    }
    static readonly string Serialized=JsonSerializer.Serialize(Sinhala);
    public string BrowserJson=>Serialized;
    string? signInLanguage;
    public string? SignInColourValue {get;private set;}
    internal void SetSignInLanguage(string? code)=>signInLanguage=code;
    public async Task LoadSignInAsync(CancellationToken token)
    {
        SignInColourValue=await SignInColour.ReadAsync(db,config["Staff:SignInHotelCode"],token,this);
    }
    public string Language=>(db.Staff?.State.DeskLanguage ?? signInLanguage)=="si"?"si":"en";
    public string this[string label]=>Translate(Language,label);
    public static string Translate(string code,string label)=>
        code=="si" && Sinhala.TryGetValue(label,out var translated)?translated:label;
}
