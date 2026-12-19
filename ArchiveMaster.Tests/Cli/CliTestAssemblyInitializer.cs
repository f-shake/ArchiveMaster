using System.Runtime.CompilerServices;
using ArchiveMaster.Cli;

namespace ArchiveMaster.Tests.Cli;

/// <summary>
/// 在测试程序集任何测试执行前，按 CLI 启动顺序注册模块自带的 JSON 转换器。
/// </summary>
/// <remarks>
/// <see cref="ArchiveMaster.Configs.AppConfig"/> 的 JsonOptions 是进程级静态实例：
/// 一旦被任何序列化使用就会变为只读，之后再经 <see cref="CommandContext.EnsureModuleConverters"/>
/// 调用 <see cref="ArchiveMaster.Configs.AppConfig.AddJsonConverter"/> 会抛
/// “This JsonSerializerOptions instance is read-only…”。
/// 全量测试时其他范围的用例可能先序列化配置，所以不能等 CLI 用例自己注册。
/// 这里只注册一次，不写文件、不改变测试数据；CLI 命令本身也是在使用配置前注册转换器。
/// </remarks>
internal static class CliTestAssemblyInitializer
{
    [ModuleInitializer]
    internal static void RegisterModuleConverters()
    {
        CommandContext.EnsureModuleConverters();
    }
}
