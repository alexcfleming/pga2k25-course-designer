using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace Pga2K25.Studio.Views;

static class PictureClipboard
{
    /// <summary>Puts a picture on the clipboard as a file and as an image, so it pastes into a chat, an email or a document; false when there is no clipboard.</summary>
    public static async Task<bool> CopyAsync(TopLevel top, string path)
    {
        if (top.Clipboard is not { } clipboard) return false;
        var item = new DataTransferItem();
        if (await top.StorageProvider.TryGetFileFromPathAsync(path) is { } file) item.SetFile(file);
        item.SetBitmap(new Bitmap(new MemoryStream(await File.ReadAllBytesAsync(path))));
        var data = new DataTransfer();
        data.Add(item);
        await clipboard.SetDataAsync(data);
        return true;
    }
}
