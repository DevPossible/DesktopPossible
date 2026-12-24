using System;
using Desktop_Frames;
using Shouldly;
using Xunit;

namespace DesktopPossible.Tests;

public class ShellParsingPathTests
{
    private const string ProgramFilesId = "{6D809377-6AF0-444B-8957-A3773F02200E}";

    [Theory]
    [InlineData(@"\OpenSCAD\openscad.exe", @"C:\Program Files\OpenSCAD\openscad.exe")]
    [InlineData("", @"C:\Program Files")]
    [InlineData("/App/app.exe", @"C:\Program Files\App\app.exe")]
    public void KnownFolderTarget_ResolvesTheShellParsingPath(string suffix, string expected)
    {
        ShellParsingPath.Resolve(ProgramFilesId + suffix, id =>
        {
            id.ShouldBe(Guid.Parse(ProgramFilesId));
            return @"C:\Program Files";
        }).ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("relative\\app.exe")]
    [InlineData("{not-a-guid}\\app.exe")]
    [InlineData(ProgramFilesId + "app.exe")]
    public void MalformedTargets_AreRejectedWithoutLookingUpAFolder(string? path)
    {
        ShellParsingPath.Resolve(path, _ => throw new InvalidOperationException()).ShouldBeEmpty();
    }

    [Fact]
    public void AbsoluteTarget_IsPreservedWithoutLookingUpAFolder()
    {
        ShellParsingPath.Resolve(@"C:\Apps\app.exe", _ => throw new InvalidOperationException())
            .ShouldBe(@"C:\Apps\app.exe");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("relative")]
    public void UnresolvableKnownFolder_IsRejected(string? folder)
    {
        ShellParsingPath.Resolve(ProgramFilesId + @"\app.exe", _ => folder).ShouldBeEmpty();
    }

    [Fact]
    public void RootedSuffix_CannotReplaceTheKnownFolder()
    {
        ShellParsingPath.Resolve(ProgramFilesId + @"\C:\Other\app.exe", _ => @"C:\Program Files").ShouldBeEmpty();
    }
}
