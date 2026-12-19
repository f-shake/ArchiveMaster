using System;
using System.IO;

namespace ArchiveMaster.Tests.Cli;

/// <summary>
/// 临时接管标准输出/输入/错误，测试结束恢复。程序集已禁用并行，因此可以安全地改全局 Console。
/// </summary>
internal sealed class ConsoleTestScope : IDisposable
{
    private readonly TextWriter originalOut = Console.Out;
    private readonly TextWriter originalError = Console.Error;
    private readonly TextReader originalIn = Console.In;

    public ConsoleTestScope()
    {
        Out = new StringWriter();
        Error = new StringWriter();
        Console.SetOut(Out);
        Console.SetError(Error);
    }

    public StringWriter Out { get; }

    public StringWriter Error { get; }

    public void SetInput(string text)
    {
        Console.SetIn(new StringReader(text));
    }

    public void Dispose()
    {
        Console.SetOut(originalOut);
        Console.SetError(originalError);
        Console.SetIn(originalIn);
    }
}

/// <summary>
/// 临时切换工作目录。CLI 的默认输出目录与相对路径校验都依赖当前目录。
/// </summary>
internal sealed class CurrentDirectoryScope : IDisposable
{
    private readonly string original = Environment.CurrentDirectory;

    public CurrentDirectoryScope(string path)
    {
        Environment.CurrentDirectory = path;
    }

    public void Dispose()
    {
        Environment.CurrentDirectory = original;
    }
}
