using Android.Content.Res;
using BydShare.Core.Web;

namespace BydShare.Sender.Cast;

/// <summary>Serves the web receiver that is embedded in the APK as assets under "web/".</summary>
internal sealed class AndroidAssetSource : IAssetSource
{
    private const string Root = "web/";
    private readonly AssetManager _assets = Android.App.Application.Context.Assets!;

    public async ValueTask<byte[]?> ReadAsync(string assetPath, CancellationToken ct)
    {
        try
        {
            using var stream = _assets.Open(Root + assetPath);
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory, ct).ConfigureAwait(false);
            return memory.ToArray();
        }
        catch (Java.IO.FileNotFoundException)
        {
            return null;
        }
    }
}
