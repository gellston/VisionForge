using Microsoft.Win32;

namespace VisionForgeDemo.Services
{
    public sealed class FileDialogService : IFileDialogService
    {
        public string OpenImageFile()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp;*.gif|모든 파일|*.*",
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        public string[] OpenImageFiles()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp;*.gif|모든 파일|*.*",
                Multiselect = true,
            };
            return dialog.ShowDialog() == true ? dialog.FileNames : null;
        }

        public string OpenTemplateFile()
        {
            var dialog = new OpenFileDialog
            {
                Filter = "VisionForge 템플릿|*.vfm|모든 파일|*.*",
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }

        public string SaveTemplateFile(string suggestedFileName)
        {
            var dialog = new SaveFileDialog
            {
                Filter = "VisionForge 템플릿|*.vfm|모든 파일|*.*",
                FileName = suggestedFileName ?? "template.vfm",
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }
    }
}
