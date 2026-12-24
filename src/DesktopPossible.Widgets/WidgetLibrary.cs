using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Desktop_Frames.Widgets;

public sealed class WidgetDefinition
{
    public int Version { get; set; } = 1;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Custom";
    public bool Website { get; set; }
    public string Html { get; set; } = "";
    public string OptionsHtml { get; set; } = "";
    public JObject Defaults { get; set; } = new();

    public void Validate()
    {
        if (Version != 1) throw new ArgumentException("Unsupported widget package version.");
        if (!Regex.IsMatch(Id ?? "", "\\A[a-z][a-z0-9-]{0,63}\\z")) throw new ArgumentException("Widget ID must use lowercase letters, numbers and hyphens, starting with a letter (maximum 64 characters).");
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 100 || Description == null || Description.Length > 1000 || string.IsNullOrWhiteSpace(Category) || Category.Length > 60)
            throw new ArgumentException("Enter a name (1–100 characters), category (1–60), and description (up to 1,000).");
        if (Html == null || Html.Length > WidgetSettings.MaximumHtmlLength || !Website && string.IsNullOrWhiteSpace(Html)) throw new ArgumentException("Supply the widget HTML (up to 512,000 characters).");
        if (string.IsNullOrWhiteSpace(OptionsHtml) || OptionsHtml.Length > WidgetSettings.MaximumHtmlLength) throw new ArgumentException("Supply the widget's options page (up to 512,000 characters).");
        WidgetContract.ValidateOptions(Defaults);
    }
    public WidgetDefinition Copy() => JObject.FromObject(this).ToObject<WidgetDefinition>()!;
}

public sealed class WidgetLibrary
{
    public const int MaximumPackageBytes = 8_000_000;
    private readonly string _directory;
    public WidgetLibrary(string? directory = null) => _directory = directory ?? Path.Combine(AppPaths.DataRoot, "WidgetLibrary");
    public IReadOnlyList<WidgetDefinition> Load(ICollection<string>? errors = null)
    {
        var widgets = BuiltIns().ToList();
        if (!Directory.Exists(_directory)) return widgets;
        foreach (string file in Directory.EnumerateFiles(_directory, "*.widget.json").Order(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var definition = ReadPackage(file);
                if (widgets.Any(w => w.Id == definition.Id)) throw new ArgumentException("Duplicate widget ID.");
                widgets.Add(definition);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
            { errors?.Add(Path.GetFileName(file) + ": widget package could not be loaded."); }
        }
        return widgets;
    }
    public void Add(WidgetDefinition definition)
    {
        definition.Validate();
        if (definition.Id.StartsWith("builtin-", StringComparison.Ordinal) || File.Exists(Path.Combine(_directory, definition.Id + ".widget.json")) || Load().Any(w => w.Id == definition.Id)) throw new ArgumentException("That widget ID is already used. Choose a new ID for this library entry.");
        Directory.CreateDirectory(_directory);
        AtomicFile.WriteAllText(Path.Combine(_directory, definition.Id + ".widget.json"), JObject.FromObject(definition).ToString());
    }
    public static WidgetDefinition ReadPackage(string path)
    {
        if (new FileInfo(path).Length > MaximumPackageBytes) throw new ArgumentException("Widget package is too large.");
        var definition = JsonConvert.DeserializeObject<WidgetDefinition>(File.ReadAllText(path), new JsonSerializerSettings { MaxDepth = 24, TypeNameHandling = TypeNameHandling.None }) ?? throw new ArgumentException("Empty widget package.");
        definition.Validate(); return definition;
    }
    public static IReadOnlyList<WidgetDefinition> BuiltIns()
    {
        string Read(string file) => File.ReadAllText(Path.Combine(Path.GetDirectoryName(typeof(WidgetLibrary).Assembly.Location)!, "Templates", file + ".html"));
        WidgetDefinition Entry(string id, string name, string description, string defaults) => new()
        {
            Id = "builtin-" + id, Name = name, Description = description, Category = "Essentials", Html = Read(id), OptionsHtml = Read(id + ".options"), Defaults = JObject.Parse(defaults)
        };
        return new[]
        {
            Entry("calculator", "Calculator", "A compact calculator with keyboard input and a choice of accent color.", """{"accent":"#315ce8","showKeyboardHelp":true}"""),
            Entry("calendar", "Calendar", "A monthly calendar with your preferred first day of the week.", """{"weekStartsOn":0,"showToday":true}"""),
            Entry("contact", "Contact card", "Keep a person's name, email, phone and location on your desktop.", """{"name":"Alex Morgan","email":"alex@example.com","phone":"+1 555 0100","location":"Chicago, IL"}"""),
            Entry("map", "Map", "An OpenStreetMap view centered on a location you choose.", """{"latitude":41.8781,"longitude":-87.6298,"zoom":12}"""),
            new WidgetDefinition { Id = "builtin-webpage", Name = "Web page", Description = "Display an existing web app, without browser navigation controls.", Category = "Web", Website = true, OptionsHtml = Read("webpage.options"), Defaults = new JObject { ["address"] = "https://example.com" } }
        };
    }
    public static WidgetDefinition FromLegacy(WidgetSettings settings)
    {
        if (settings.Definition != null) return settings.Definition.Copy();
        if (settings.Source == WidgetSource.Website)
        {
            var website = BuiltIns().Single(w => w.Website); website.Defaults["address"] = settings.Address; return website;
        }
        // Exact original sample fingerprints only: never replace user-edited HTML by guessing from its title.
        string fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(settings.Html.Replace("\r\n", "\n").Trim())));
        string? sample = fingerprint switch
        {
            "46ECBE9E810FD1511EBE6C7A7332A273D3562753FCC3283C3EB2F06F740AA103" => "builtin-calculator",
            "8B5B54D78FF4D1BFC47704F86FC5C7745EABC1E10376807166A9CD7BD6E5A1E5" => "builtin-calendar",
            "E495C35275492447FC44ADA5043A7850ED3CF3567FEAEE85DBA81FAA651723A9" => "builtin-contact",
            _ => null
        };
        if (sample != null) return BuiltIns().Single(w => w.Id == sample);
        return new WidgetDefinition { Id = "custom-existing", Name = "Existing widget", Description = "Your existing HTML content, preserved.", Html = settings.Html + "<script>window.desktopWidget ??= {mount(options){}};</script>", OptionsHtml = WidgetContract.EmptyOptionsPage };
    }
}

public static class WidgetContract
{
    public const int MaximumOptionsLength = 64_000;
    public const string EmptyOptionsPage = "<!doctype html><style>body{font:15px system-ui;color:#475569;margin:20px}</style><p>This widget has no additional settings.</p><script>let value={};window.desktopWidgetOptions={load(options){value=options},save(){return value}};</script>";
    public static void ValidateOptions(JObject? options)
    {
        if (options == null || options.ToString(Formatting.None).Length > MaximumOptionsLength) throw new ArgumentException("Widget settings must be a JSON object of no more than 64,000 characters.");
        using var reader = new JsonTextReader(new StringReader(options.ToString(Formatting.None))) { MaxDepth = 16 }; JToken.ReadFrom(reader);
    }
    public static string LoadScript(JObject options, bool optionsPage)
    {
        ValidateOptions(options);
        string json = JsonConvert.SerializeObject(options.ToString(Formatting.None), new JsonSerializerSettings { StringEscapeHandling = StringEscapeHandling.EscapeHtml });
        string target = optionsPage ? "desktopWidgetOptions.load" : "desktopWidget.mount";
        return "(()=>{try {const result=window." + target + "(JSON.parse(" + json + "));if(result&&typeof result.then==='function')throw Error('Widget entry functions must return synchronously.');return {ok:true}}catch(e){return {ok:false,error:String(e.message||e).slice(0,300)}}})()";
    }
    public const string SaveScript = "(()=>{try {const options=window.desktopWidgetOptions.save();if(!options||typeof options!=='object'||Array.isArray(options)||typeof options.then==='function')throw Error('save() must return a settings object.');return {ok:true,options}}catch(e){return {ok:false,error:String(e.message||e).slice(0,300)}}})()";
    public static JObject ReadResult(string json)
    {
        if (json.Length > MaximumOptionsLength * 6 + 2048) throw new ArgumentException("Widget settings response is too large.");
        var result = JsonConvert.DeserializeObject<JObject>(json, new JsonSerializerSettings { MaxDepth = 20 }) ?? throw new ArgumentException("The widget did not return a settings result.");
        if ((bool?)result["ok"] != true) throw new ArgumentException((string?)result["error"] ?? "The widget's entry function could not be called.");
        return result;
    }
}
