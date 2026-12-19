using System;
using ArchiveMaster.Enums;
using CommunityToolkit.Mvvm.ComponentModel;
using FzLib.IO;

namespace ArchiveMaster.Configs
{
    public partial class FileFilterOperationConfig : ConfigBase
    {
        [ObservableProperty]
        private string sourceDirs;

        [ObservableProperty]
        private string targetDir;

        [ObservableProperty]
        private FileFilterOperationType type = FileFilterOperationType.Copy;

        [ObservableProperty]
        private FileFilterRule pathFilter = new FileFilterRule();

        [ObservableProperty]
        private DateTime? earliestTime = null;

        [ObservableProperty]
        private DateTime? latestTime =null;

        [ObservableProperty]
        private long? minLength = null;

        [ObservableProperty]
        private long? maxLength = null;

        [ObservableProperty]
        private FileFilterOperationTargetFileNameMode targetFileNameMode =
            FileFilterOperationTargetFileNameMode.PreserveDirectoryStructure;

        [ObservableProperty]
        private HashAlgorithmType hashType = HashAlgorithmType.SHA256;

        public override void Check()
        {
            CheckEmpty(SourceDirs, "源目录");
            if (Type is FileFilterOperationType.Copy or FileFilterOperationType.Move
                or FileFilterOperationType.HardLink or FileFilterOperationType.SymbolLink)
            {
                CheckEmpty(TargetDir, "目标目录");
            }
        }
    }
}
