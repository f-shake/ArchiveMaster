using Android.App;
using Android.Runtime;
using ArchiveMaster.Helpers;
using ArchiveMaster.Platforms;
using Avalonia;
using Avalonia.Android;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace ArchiveMaster.UI.Android
{
    [Application]
    public class Application : AvaloniaAndroidApplication<App>
    {
        protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        {
            Initializer.ServiceInitializing += OnServiceInitializing;
            FileHelper.AndroidExternalFilesDir = GetExternalFilesDir(string.Empty).AbsolutePath
                .Split(["Android"], StringSplitOptions.None)[0];
            // Android系统Noto CJK的TTC字符映射在Avalonia中读不到字形，改由随包分发的Noto Sans SC回退。
            return base.CustomizeAppBuilder(builder)
                .With(new FontManagerOptions
                {
                    FontFallbacks =
                    [
                        new FontFallback
                        {
                            FontFamily = new FontFamily("avares://ArchiveMaster.UI.Android/Fonts/NotoSansSC-VF.ttf#Noto Sans SC")
                        }
                    ]
                });
        }

        private static void OnServiceInitializing(object sender, Initializer.ServiceInitializingEventArgs e)
        {
            // Activity重建后必须解析当前实例；单例会一直缓存首个已销毁的Activity
            e.Services.AddTransient<IPermissionService>(_ => GetMainActivity());
            e.Services.AddTransient<IBackCommandService>(_ => GetMainActivity());
            e.Services.AddTransient<IViewPadding>(_ => GetMainActivity());
        }

        private static MainActivity GetMainActivity()
        {
            return MainActivity.Instance ?? throw new InvalidOperationException("Android主Activity尚未创建");
        }
    }
}
