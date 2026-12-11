using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrmLeadManagement.Models;

namespace CrmLeadManagement.Services;

public interface IFileStorage
{
    string ProviderName { get; }
    Task<string> SaveAsync(IFormFile file, string folder, CancellationToken cancellationToken = default);
    Task DeleteAsync(string? pathOrUrl, CancellationToken cancellationToken = default);
}

public sealed class LocalFileStorage : IFileStorage
{
    public string ProviderName => "Local";

    public async Task<string> SaveAsync(IFormFile file, string folder, CancellationToken cancellationToken = default)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{ext}";
        var targetDir = Path.Combine(FinanceAttachmentService.UploadsPath, folder);
        Directory.CreateDirectory(targetDir);

        var fullPath = Path.Combine(targetDir, fileName);
        await using var stream = new FileStream(fullPath, FileMode.Create);
        await file.CopyToAsync(stream, cancellationToken);

        return $"/uploads/{folder}/{fileName}";
    }

    public Task DeleteAsync(string? pathOrUrl, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl))
            return Task.CompletedTask;

        var trimmed = pathOrUrl.Trim();
        if (!trimmed.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
            return Task.CompletedTask;

        var relative = trimmed.Substring("/uploads/".Length).Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.Combine(FinanceAttachmentService.UploadsPath, relative);
        if (File.Exists(fullPath))
            File.Delete(fullPath);

        return Task.CompletedTask;
    }
}

public sealed class CloudinaryFileStorage : IFileStorage
{
    private readonly HttpClient _http;
    private readonly string _cloudName;
    private readonly string _apiKey;
    private readonly string _apiSecret;
    private readonly string _baseFolder;

    public string ProviderName => "Cloudinary";

    public CloudinaryFileStorage(HttpClient http, IConfiguration config)
    {
        _http = http;
        _cloudName = FirstNonEmpty(
            config["Cloudinary:CloudName"],
            Environment.GetEnvironmentVariable("CLOUDINARY_CLOUD_NAME")) ?? "";
        _apiKey = FirstNonEmpty(
            config["Cloudinary:ApiKey"],
            Environment.GetEnvironmentVariable("CLOUDINARY_API_KEY")) ?? "";
        _apiSecret = FirstNonEmpty(
            config["Cloudinary:ApiSecret"],
            Environment.GetEnvironmentVariable("CLOUDINARY_API_SECRET")) ?? "";
        _baseFolder = FirstNonEmpty(
            config["Cloudinary:Folder"],
            Environment.GetEnvironmentVariable("CLOUDINARY_FOLDER")) ?? "crm-uploads";
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_cloudName) &&
        !string.IsNullOrWhiteSpace(_apiKey) &&
        !string.IsNullOrWhiteSpace(_apiSecret);

    public async Task<string> SaveAsync(IFormFile file, string folder, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("Cloudinary credentials are not configured.");

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var targetFolder = string.IsNullOrWhiteSpace(folder) ? _baseFolder : $"{_baseFolder}/{folder.Trim('/')}";
        var signature = Sign(new SortedDictionary<string, string>
        {
            ["folder"] = targetFolder,
            ["timestamp"] = timestamp
        });

        using var form = new MultipartFormDataContent();
        await using var stream = file.OpenReadStream();
        using var fileContent = new StreamContent(stream);
        form.Add(fileContent, "file", file.FileName);
        form.Add(new StringContent(_apiKey), "api_key");
        form.Add(new StringContent(timestamp), "timestamp");
        form.Add(new StringContent(targetFolder), "folder");
        form.Add(new StringContent(signature), "signature");

        var url = $"https://api.cloudinary.com/v1_1/{_cloudName}/image/upload";
        using var response = await _http.PostAsync(url, form, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Cloudinary upload failed ({(int)response.StatusCode}): {body}");

        using var doc = JsonDocument.Parse(body);
        if (doc.RootElement.TryGetProperty("secure_url", out var secureUrl) &&
            secureUrl.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(secureUrl.GetString()))
        {
            return secureUrl.GetString()!;
        }

        throw new InvalidOperationException("Cloudinary response did not include secure_url.");
    }

    public async Task DeleteAsync(string? pathOrUrl, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(pathOrUrl))
            return;

        var publicId = ExtractPublicId(pathOrUrl);
        if (string.IsNullOrWhiteSpace(publicId))
            return;

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var signature = Sign(new SortedDictionary<string, string>
        {
            ["public_id"] = publicId,
            ["timestamp"] = timestamp
        });

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["public_id"] = publicId,
            ["api_key"] = _apiKey,
            ["timestamp"] = timestamp,
            ["signature"] = signature
        });

        var url = $"https://api.cloudinary.com/v1_1/{_cloudName}/image/destroy";
        using var _ = await _http.PostAsync(url, form, cancellationToken);
    }

    private string Sign(SortedDictionary<string, string> parameters)
    {
        var payload = string.Join("&", parameters.Select(kv => $"{kv.Key}={kv.Value}")) + _apiSecret;
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string? ExtractPublicId(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return null;

        var path = uri.AbsolutePath;
        var uploadMarker = "/upload/";
        var idx = path.IndexOf(uploadMarker, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;

        var afterUpload = path[(idx + uploadMarker.Length)..].TrimStart('/');
        var parts = afterUpload.Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (parts.Count > 0 && parts[0].Length > 1 && parts[0][0] == 'v' && parts[0][1..].All(char.IsDigit))
            parts.RemoveAt(0);

        if (parts.Count == 0) return null;
        var joined = string.Join("/", parts);
        var ext = Path.GetExtension(joined);
        return string.IsNullOrEmpty(ext) ? joined : joined[..^ext.Length];
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
}
