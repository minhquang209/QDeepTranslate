using System.IO;
using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class AppDataPathsTests
{
    [Fact]
    public void DetectsProgramFilesAndSubdirectoriesAsProtected()
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(pf))
        {
            Assert.True(AppDataPaths.IsProtectedProgramFilesDirectory(pf));
            Assert.True(AppDataPaths.IsProtectedProgramFilesDirectory(Path.Combine(pf, "QDeepTranslate")));
        }

        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(pf86))
        {
            Assert.True(AppDataPaths.IsProtectedProgramFilesDirectory(Path.Combine(pf86, "QDeepTranslate")));
        }

        Assert.False(AppDataPaths.IsProtectedProgramFilesDirectory(@"D:\Dev\QDeepTranslate\dist\QDeepTranslate"));
        Assert.False(AppDataPaths.IsProtectedProgramFilesDirectory(null));
    }

    [Fact]
    public void HonorsExplicitBaseDirectoryAndResolvesWritableFallbackOtherwise()
    {
        string custom = @"C:\Temp\CustomQDeep";
        Assert.Equal(custom, AppDataPaths.ResolveUserDataDirectory(custom));

        string resolved = AppDataPaths.ResolveUserDataDirectory();
        Assert.False(string.IsNullOrWhiteSpace(resolved));
        Assert.True(Directory.Exists(resolved));
    }
}
