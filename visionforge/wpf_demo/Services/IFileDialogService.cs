using System;

namespace VisionForgeDemo.Services
{
    // ViewModel 에서 OpenFile/SaveFile 을 직접 띄우지 않는다. 취소하면 null.
    public interface IFileDialogService
    {
        string OpenImageFile();
        // 여러 장을 한 번에 골라 파일 리스트에 채운다. 취소 시 null.
        string[] OpenImageFiles();
        string OpenTemplateFile();
        string SaveTemplateFile(string suggestedFileName);
    }
}
