using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace ArchiveMaster.Tests.TextTools;

/// <summary>
/// 临时替换静态 <see cref="HostServices.Provider"/>，供需要依赖注入的 ViewModel 用例使用。
/// </summary>
internal sealed class TestHostServicesScope : IDisposable
{
    private static readonly PropertyInfo ProviderProperty = typeof(HostServices).GetProperty("Provider",
        BindingFlags.Static | BindingFlags.NonPublic)!;

    private readonly IServiceProvider previous;
    private readonly ServiceProvider provider;

    public TestHostServicesScope(Action<IServiceCollection> configure)
    {
        previous = (IServiceProvider)ProviderProperty.GetValue(null);
        var services = new ServiceCollection();
        configure(services);
        provider = services.BuildServiceProvider();
        ProviderProperty.SetValue(null, provider);
    }

    public void Dispose()
    {
        ProviderProperty.SetValue(null, previous);
        provider.Dispose();
    }
}
