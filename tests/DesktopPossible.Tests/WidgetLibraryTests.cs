using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Desktop_Frames.Widgets;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class WidgetLibraryTests
{
    private static WidgetDefinition Custom() => new() { Id = "my-widget", Name = "My widget", Category = "Tools", Html = "<h1>Hello</h1><script>window.desktopWidget={mount(o){}}</script>", OptionsHtml = WidgetContract.EmptyOptionsPage, Defaults = new JObject { ["value"] = "Hello" } };
    [Theory]
    [InlineData("")]
    [InlineData("../outside")]
    [InlineData("UPPER")]
    [InlineData("a/b")]
    [InlineData("a\\b")]
    [InlineData("1-first")]
    [InlineData("two words")]
    public void PackageIdsCannotEscapeLibrary(string id)
    {
        var definition = Custom(); definition.Id = id; Should.Throw<ArgumentException>(definition.Validate);
    }
    [Fact]
    public void PackageBoundsAndSchemaAreValidated()
    {
        var definition = Custom(); definition.Version = 2; Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Name = ""; Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Name = new string('a', 101); Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Category = ""; Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Description = new string('a', 1001); Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Html = " "; Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Html = new string('a', WidgetSettings.MaximumHtmlLength + 1); Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.OptionsHtml = ""; Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.OptionsHtml = new string('a', WidgetSettings.MaximumHtmlLength + 1); Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Defaults = null!; Should.Throw<ArgumentException>(definition.Validate);
        definition = Custom(); definition.Id = new string('a', 65); Should.Throw<ArgumentException>(definition.Validate);
    }
    [Fact]
    public void LibraryPersistsPackagesAndIsolatesBadOnesWithoutOverwriting()
    {
        string root = Path.Combine(Path.GetTempPath(), "widget-library-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var library = new WidgetLibrary(root); library.Load().Count.ShouldBe(5); Directory.Exists(root).ShouldBeFalse();
            library.Add(Custom()); var loaded = library.Load().Single(w => w.Id == "my-widget"); loaded.Defaults["value"]!.Value<string>().ShouldBe("Hello");
            loaded.Name = "Mutated"; library.Load().Single(w => w.Id == "my-widget").Name.ShouldBe("My widget");
            Should.Throw<ArgumentException>(() => library.Add(Custom()));
            var reserved = Custom(); reserved.Id = "builtin-new"; Should.Throw<ArgumentException>(() => library.Add(reserved));
            File.WriteAllText(Path.Combine(root, "broken.widget.json"), "not JSON"); var errors = new List<string>(); library.Load(errors).Count.ShouldBe(6); errors.Count.ShouldBe(1);
            var collision = Custom(); collision.Id = "broken"; Should.Throw<ArgumentException>(() => library.Add(collision)); File.ReadAllText(Path.Combine(root, "broken.widget.json")).ShouldBe("not JSON");
            File.WriteAllText(Path.Combine(root, "duplicate.widget.json"), JObject.FromObject(Custom()).ToString()); library.Load(errors).Count.ShouldBe(6);
            string large = Path.Combine(root, "large.widget.json"); using (var file = File.Create(large)) file.SetLength(WidgetLibrary.MaximumPackageBytes + 1L);
            Should.Throw<ArgumentException>(() => WidgetLibrary.ReadPackage(large));
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
    [Fact]
    public void BuiltInsHaveIndependentPagesAndDefaults()
    {
        foreach (var widget in WidgetLibrary.BuiltIns())
        {
            widget.Validate(); widget.OptionsHtml.ShouldContain("desktopWidgetOptions");
            if (!widget.Website) widget.Html.ShouldContain("desktopWidget");
        }
        var first = WidgetLibrary.BuiltIns()[0]; first.Defaults["accent"] = "changed"; WidgetLibrary.BuiltIns()[0].Defaults["accent"]!.Value<string>().ShouldBe("#315ce8");
    }
    [Fact]
    public void LegacyContentIsPreservedAndLibraryDefinitionsAreSnapshots()
    {
        var legacy = new WidgetSettings { Source = WidgetSource.Html, Html = "<h1>My custom page</h1>" };
        var converted = WidgetLibrary.FromLegacy(legacy); converted.Html.ShouldStartWith(legacy.Html); converted.OptionsHtml.ShouldContain("no additional settings");
        var website = WidgetLibrary.FromLegacy(new() { Address = "https://example.com/my-app" }); website.Website.ShouldBeTrue(); website.Defaults["address"]!.Value<string>().ShouldEndWith("/my-app");
        var settings = new WidgetSettings { Source = WidgetSource.Library, Definition = Custom(), Options = new JObject { ["nested"] = new JObject { ["v"] = 1 } } };
        settings.Validate(); var copy = settings.Copy(); copy.Definition!.Name = "changed"; copy.Options["nested"]!["v"] = 2;
        settings.Definition.Name.ShouldBe("My widget"); settings.Options["nested"]!["v"]!.Value<int>().ShouldBe(1);
        WidgetLibrary.FromLegacy(settings).ShouldNotBeSameAs(settings.Definition);
        var frame = new JObject { ["Widget"] = new JObject { ["Future"] = 1, ["Options"] = new JObject { ["removed"] = true } } };
        settings.Apply(frame, "Widget"); frame["Widget"]!["Future"]!.Value<int>().ShouldBe(1); frame["Widget"]!["Options"]!["removed"].ShouldBeNull();
        WidgetSettings.Read(JObject.Parse(frame.ToString())).Definition!.Name.ShouldBe("My widget");
    }
    [Fact]
    public void OriginalSamplesGainOptionsWithoutReplacingEditedCopies()
    {
        string html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "legacy-widget-calendar.html"));
        var legacy = new WidgetSettings { Source = WidgetSource.Html, Html = html };
        WidgetLibrary.FromLegacy(legacy).Id.ShouldBe("builtin-calendar");
        legacy.Html += "<!-- user change -->"; WidgetLibrary.FromLegacy(legacy).Id.ShouldBe("custom-existing");
    }
    [Fact]
    public void LibrarySettingsRequireDefinitionAndValidWebsiteParameter()
    {
        Should.Throw<ArgumentException>(() => new WidgetSettings { Source = WidgetSource.Library }.Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Source = WidgetSource.Library, Definition = WidgetLibrary.BuiltIns().Single(w => w.Website), Options = new JObject { ["address"] = "file:///C:/secret" } }.Validate());
        Should.Throw<ArgumentException>(() => new WidgetSettings { Source = WidgetSource.Library, Definition = Custom(), Options = null! }.Validate());
    }
    [Fact]
    public void OptionsContractBoundsJsonAndTreatsScriptLikeData()
    {
        var options = new JObject { ["message"] = "</script>\";alert('oops');\n" };
        string script = WidgetContract.LoadScript(options, false); script.ShouldContain("desktopWidget.mount"); script.ShouldContain("JSON.parse"); script.ShouldNotContain("</script>");
        WidgetContract.LoadScript(options, true).ShouldContain("desktopWidgetOptions.load");
        WidgetContract.ReadResult("""{"ok":true,"options":{"value":123}}""")["options"]!["value"]!.Value<int>().ShouldBe(123);
        Should.Throw<ArgumentException>(() => WidgetContract.ReadResult("""{"ok":false,"error":"Enter a name."}""")).Message.ShouldBe("Enter a name.");
        Should.Throw<ArgumentException>(() => WidgetContract.ReadResult("null"));
        Should.Throw<ArgumentException>(() => WidgetContract.ReadResult(new string('x', WidgetContract.MaximumOptionsLength * 6 + 2049)));
        Should.Throw<ArgumentException>(() => WidgetContract.ValidateOptions(new JObject { ["x"] = new string('x', WidgetContract.MaximumOptionsLength) }));
        var deep = new JObject(); var current = deep; for (int i = 0; i < 20; i++) { var next = new JObject(); current["x"] = next; current = next; }
        Should.Throw<JsonException>(() => WidgetContract.ValidateOptions(deep));
    }
    [Fact]
    public Task ChooserShowsLibraryCardsWithoutSourceCodeAndReturnsOwnOptions() => WidgetViewTests.OnSta(async () =>
    {
        var browser = new WidgetViewTests.FakeOptionsBrowser(); WidgetSettings? saved = null;
        using var editor = new WidgetEditor(new JObject(), (_, s) => saved = s, () => { }, WidgetLibrary.BuiltIns(), () => browser);
        await editor.Ready; editor.Library.Items.Count.ShouldBe(5); editor.WidgetName.Text.ShouldBe("Calculator");
        browser.Values["accent"] = "#ff0000"; await editor.SaveAsync(); saved!.Options["accent"]!.Value<string>().ShouldBe("#ff0000"); saved.Definition!.Name.ShouldBe("Calculator"); saved.Html.ShouldBeEmpty(); saved.Address.ShouldBeEmpty();
        browser.Values["accent"] = "#000000"; saved.Options["accent"]!.Value<string>().ShouldBe("#ff0000");
        await editor.SelectAsync(WidgetLibrary.BuiltIns()[1], WidgetLibrary.BuiltIns()[1].Defaults); editor.WidgetName.Text.ShouldBe("Calendar");
    });
    [Fact]
    public Task ClosingOrChangingSelectionRejectsLateOptionsRead() => WidgetViewTests.OnSta(async () =>
    {
        var pending = new TaskCompletionSource<JObject>(TaskCreationOptions.RunContinuationsAsynchronously); int saves = 0;
        var first = new WidgetViewTests.FakeOptionsBrowser { Reading = pending.Task };
        var next = new WidgetViewTests.FakeOptionsBrowser(); int created = 0;
        using var editor = new WidgetEditor(new JObject(), (_, _) => saves++, () => { }, WidgetLibrary.BuiltIns(), () => ++created == 1 ? first : next);
        await editor.Ready; Task save = editor.SaveAsync(); await editor.SelectAsync(WidgetLibrary.BuiltIns()[1], new JObject()); pending.SetResult(new JObject()); await save;
        saves.ShouldBe(0); first.Disposals.ShouldBe(1);
        var pendingClose = new TaskCompletionSource<JObject>(TaskCreationOptions.RunContinuationsAsynchronously); next.Reading = pendingClose.Task;
        save = editor.SaveAsync(); editor.Dispose(); pendingClose.SetResult(new JObject()); await save; saves.ShouldBe(0); next.Disposals.ShouldBe(1);
    });
    [Fact]
    public Task OptionsValidationErrorKeepsEditorOpenAndFailureCannotSave() => WidgetViewTests.OnSta(async () =>
    {
        int saves = 0; var browser = new WidgetViewTests.FakeOptionsBrowser { Reading = Task.FromException<JObject>(new ArgumentException("Enter a contact name.")) };
        using var editor = new WidgetEditor(new JObject(), (_, _) => saves++, () => { }, WidgetLibrary.BuiltIns(), () => browser);
        await editor.Ready; await editor.SaveAsync(); editor.Error.Text.ShouldBe("Enter a contact name."); saves.ShouldBe(0);
        var failed = new WidgetViewTests.FakeOptionsBrowser { Loading = Task.FromException(new Exception("secret")) };
        using var broken = new WidgetEditor(new JObject(), (_, _) => saves++, () => { }, WidgetLibrary.BuiltIns(), () => failed);
        await broken.Ready; await broken.SaveAsync(); saves.ShouldBe(0); broken.Error.Text.ShouldNotContain("secret"); failed.Disposals.ShouldBe(1);
    });
}
