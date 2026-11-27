using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Piston.Application.Common;
using Piston.Infrastructure.Options;
using QRCoder;

namespace Piston.Infrastructure.Rendering;

/// <summary>QR codes as PNG with QRCoder (pure managed code, no System.Drawing, so it runs in Docker on Linux).</summary>
public sealed class QrCoderGenerator : IQrCodeGenerator
{
    public byte[] Png(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        return new PngByteQRCode(data).GetGraphic(pixelsPerModule: 10);
    }
}

/// <summary>
/// Links into the PWA. App:PublicWebUrl when set (dev: the Web app's own port, prod: the public URL);
/// otherwise the address of the current request, which is right when the API serves the PWA itself.
/// </summary>
public sealed class AppLinks(IOptions<AppOptions> options, IHttpContextAccessor accessor) : IAppLinks
{
    public string PassportUrl(string token) => $"{BaseUrl()}/p/{Uri.EscapeDataString(token)}";

    private string BaseUrl()
    {
        if (!string.IsNullOrWhiteSpace(options.Value.PublicWebUrl))
        {
            return options.Value.PublicWebUrl.TrimEnd('/');
        }

        var request = accessor.HttpContext?.Request;
        return request is null ? "http://localhost" : $"{request.Scheme}://{request.Host}{request.PathBase}";
    }
}
