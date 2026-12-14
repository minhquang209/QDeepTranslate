using QDeepTranslate.Services;
using Xunit;

namespace QDeepTranslate.Tests;

public sealed class UpdateServiceTests
{
    [Fact]
    public void BuildUpdateBatchScript_UsesUtf8CodePageAndQuotesUnicodePaths()
    {
        string tempExe = @"C:\Users\Nam Nguyễn\AppData\Local\Temp\update.exe";
        string curExe = @"D:\Công việc\QDeepTranslate\QDeepTranslate.exe";

        string script = UpdateService.BuildUpdateBatchScript(4321, tempExe, curExe);

        Assert.Contains("chcp 65001 >NUL", script);
        Assert.Contains("set PID=4321", script);
        Assert.Contains($"move /Y \"{tempExe}\" \"{curExe}\" >NUL", script);
        Assert.Contains($"start \"\" \"{curExe}\"", script);
    }
}
