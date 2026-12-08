using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace BydShare.Core.Web;

/// <summary>
/// The phone's own TLS certificate for the HTTPS web receiver (browsers enable WebCodecs only in secure
/// contexts). Generated once and persisted in app-private storage; the user accepts the browser warning once.
/// </summary>
public static class SelfSignedCertificate
{
    private const string FilePassword = "bydshare"; // the file lives in private storage; this only avoids an empty password
    private static readonly TimeSpan RenewBefore = TimeSpan.FromDays(30);

    /// <summary>Loads the persisted certificate, or creates and saves a new one (also when the file is corrupt or nearly expired).</summary>
    public static X509Certificate2 LoadOrCreate(string pfxPath, DateTimeOffset? now = null)
    {
        var clock = now ?? DateTimeOffset.UtcNow;
        if (File.Exists(pfxPath))
        {
            try
            {
                var existing = Load(File.ReadAllBytes(pfxPath));
                if (existing.HasPrivateKey && existing.NotAfter.ToUniversalTime() > (clock + RenewBefore).UtcDateTime) return existing;
                existing.Dispose();
            }
            catch (CryptographicException) { /* corrupt: regenerate */ }
        }

        var created = Create(clock);
        var directory = Path.GetDirectoryName(pfxPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        File.WriteAllBytes(pfxPath, created.Export(X509ContentType.Pfx, FilePassword));
        return created;
    }

    public static X509Certificate2 Create(DateTimeOffset now)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=BydShare", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));

        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName("bydshare.local");
        names.AddDnsName("localhost");
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());

        using var selfSigned = request.CreateSelfSigned(now.AddDays(-1), now.AddYears(10));
        // Round-trip through PKCS#12 so the private key is usable by SslStream on every platform.
        return Load(selfSigned.Export(X509ContentType.Pfx, FilePassword));
    }

    private static X509Certificate2 Load(byte[] pfx) =>
        X509CertificateLoader.LoadPkcs12(pfx, FilePassword, X509KeyStorageFlags.Exportable);
}
