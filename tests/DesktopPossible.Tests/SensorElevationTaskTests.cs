using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class SensorElevationTaskTests
{
    private const string Sid = "S-1-5-21-111-222-333-1001";
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "Protected helper fixture");
    private static readonly string Executable = Path.Combine(Root, Sid, "00112233445566778899aabbccddeeff", "DesktopPossible.exe");
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

    [Fact]
    public void SavedTaskIsInteractiveSensorOnlyAndWorksOnBatteryWithoutLogonTrigger()
    {
        string xml = SensorElevationTaskDefinition.Create(Sid, Executable);
        SensorElevationTaskDefinition.Validate(xml, Sid, Root).ShouldBe(Executable);
        var doc = XDocument.Parse(xml);
        doc.Descendants(Ns + "LogonType").Single().Value.ShouldBe("InteractiveToken");
        doc.Descendants(Ns + "RunLevel").Single().Value.ShouldBe("HighestAvailable");
        doc.Descendants(Ns + "DisallowStartIfOnBatteries").Single().Value.ShouldBe("false");
        doc.Descendants(Ns + "StopIfGoingOnBatteries").Single().Value.ShouldBe("false");
        doc.Descendants(Ns + "ExecutionTimeLimit").Single().Value.ShouldBe("PT0S");
        doc.Descendants(Ns + "Triggers").ShouldBeEmpty();
        doc.Descendants(Ns + "Exec").ShouldHaveSingleItem();
        doc.Descendants(Ns + "Arguments").Single().Value.ShouldNotContain("$(Arg");
        SensorElevationTaskDefinition.Name(Sid).ShouldBe("DesktopPossible Sensors " + Sid);
    }

    [Fact]
    public void RequestPathIsEncodedAsDataInFixedLauncher()
    {
        string path = "C:\\Users\\quoted\"name\\é\\request";
        string script = SensorElevationTaskDefinition.CreateLauncherScript(path);
        string literal = script.Split('\n')[0]["var requestPath = ".Length..].Trim().TrimEnd(';');
        Newtonsoft.Json.JsonConvert.DeserializeObject<string>(literal).ShouldBe(path);
        script.ShouldNotContain("$(Arg");
    }

    [Theory]
    [InlineData("UserId", "S-1-5-21-111-222-333-1002")]
    [InlineData("LogonType", "Password")]
    [InlineData("RunLevel", "LeastPrivilege")]
    [InlineData("Command", "cmd.exe")]
    [InlineData("Arguments", "--create")]
    [InlineData("WorkingDirectory", "C:\\Users\\Public")]
    [InlineData("Enabled", "false")]
    [InlineData("Enabled", "0")]
    public void RejectsChangedTaskAuthorityOrAction(string element, string value)
    {
        var doc = XDocument.Parse(SensorElevationTaskDefinition.Create(Sid, Executable));
        doc.Descendants(Ns + element).Single().Value = value;
        Should.Throw<InvalidDataException>(() => SensorElevationTaskDefinition.Validate(doc.ToString(), Sid, Root));
    }

    [Theory]
    [InlineData("extra-action")]
    [InlineData("trigger")]
    [InlineData("outside-root")]
    [InlineData("wrong-account-folder")]
    [InlineData("traversal")]
    [InlineData("not-version")]
    public void RejectsAdditionalActionsAndUnprotectedExecutables(string alteration)
    {
        string path = alteration switch
        {
            "outside-root" => Path.Combine(Root + "-other", Sid, "00112233445566778899aabbccddeeff", "DesktopPossible.exe"),
            "wrong-account-folder" => Executable.Replace("-1001", "-1002"),
            "traversal" => Path.Combine(Root, Sid, "..", "00112233445566778899aabbccddeeff", "DesktopPossible.exe"),
            "not-version" => Executable.Replace("00112233445566778899aabbccddeeff", "current"),
            _ => Executable
        };
        var doc = XDocument.Parse(SensorElevationTaskDefinition.Create(Sid, path));
        if (alteration == "extra-action") doc.Descendants(Ns + "Actions").Single().Add(new XElement(Ns + "Exec"));
        if (alteration == "trigger") doc.Root!.Add(new XElement(Ns + "Triggers", new XElement(Ns + "LogonTrigger")));
        Should.Throw<Exception>(() => SensorElevationTaskDefinition.Validate(doc.ToString(), Sid, Root));
    }

    [Theory]
    [InlineData("S-1-5-32-544")]
    [InlineData("not-a-sid")]
    public void DoesNotAcceptGroupsOrArbitraryTaskNames(string sid) =>
        Should.Throw<ArgumentException>(() => SensorElevationTaskDefinition.Name(sid));
}
