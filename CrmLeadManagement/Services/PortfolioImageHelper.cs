namespace CrmLeadManagement.Services;

/// <summary>
/// Shared helper for validating, saving, deleting, and resolving URLs
/// for Product, Service, and Industry images uploaded via multipart/form-data.
/// </summary>
public static class PortfolioImageHelper
{
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".webp" };
    private const long MaxImageBytes = 5 * 1024 * 1024; // 5 MB
    private const long MaxPdfBytes = 10 * 1024 * 1024; // 10 MB

    public static IFormFile? PickFile(IFormFile? primary, IFormFile? fallback, HttpRequest request)
    {
        if (primary is { Length: > 0 }) return primary;
        if (fallback is { Length: > 0 }) return fallback;
        if (request.HasFormContentType && request.Form.Files.Count > 0)
        {
            var first = request.Form.Files.FirstOrDefault(f =>
                f.Length > 0 &&
                !IsPdfFieldName(f.Name) &&
                !string.Equals(Path.GetExtension(f.FileName), ".pdf", StringComparison.OrdinalIgnoreCase));
            if (first != null) return first;
        }
        return null;
    }

    public static IFormFile? PickPdfFile(IFormFile? primary, IFormFile? fallback, HttpRequest request)
    {
        if (primary is { Length: > 0 }) return primary;
        if (fallback is { Length: > 0 }) return fallback;
        if (request.HasFormContentType && request.Form.Files.Count > 0)
        {
            var namedMatch = request.Form.Files.FirstOrDefault(f =>
                f.Length > 0 && IsPdfFieldName(f.Name));
            if (namedMatch != null) return namedMatch;

            var extMatch = request.Form.Files.FirstOrDefault(f =>
                f.Length > 0 &&
                !string.Equals(f.Name, "image", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(Path.GetExtension(f.FileName), ".pdf", StringComparison.OrdinalIgnoreCase));
            if (extMatch != null) return extMatch;
        }
        return null;
    }

    private static bool IsPdfFieldName(string? name) =>
        !string.IsNullOrWhiteSpace(name) &&
        (string.Equals(name, "pdf", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(name, "pdfFile", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(name, "pdf_file", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(name, "brochure", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(name, "document", StringComparison.OrdinalIgnoreCase));

    public static string? ValidateImage(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            return "Only JPG, JPEG, PNG or WEBP images are allowed.";
        }
        if (file.Length > MaxImageBytes)
        {
            return "Image size must be under 5 MB.";
        }
        return null;
    }

    public static string? ValidatePdf(IFormFile? file)
    {
        if (file == null || file.Length == 0) return null;
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!string.Equals(ext, ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            return "Only PDF files (.pdf) are allowed.";
        }
        if (file.Length > MaxPdfBytes)
        {
            return "PDF size must be under 10 MB.";
        }
        return null;
    }

    public static async Task<string> SaveImageAsync(IWebHostEnvironment env, string subfolder, IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        var fileName = $"{Guid.NewGuid():N}{ext}";
        var webRoot = string.IsNullOrWhiteSpace(env.WebRootPath)
            ? Path.Combine(env.ContentRootPath, "wwwroot")
            : env.WebRootPath;

        var folder = Path.Combine(webRoot, "uploads", subfolder);
        Directory.CreateDirectory(folder);

        var filePath = Path.Combine(folder, fileName);
        await using var stream = new FileStream(filePath, FileMode.Create);
        await file.CopyToAsync(stream);

        return $"/uploads/{subfolder}/{fileName}";
    }

    public static Task<string> SavePdfAsync(IWebHostEnvironment env, string subfolder, IFormFile file) =>
        SaveImageAsync(env, subfolder, file);

    public static void DeleteImage(IWebHostEnvironment env, string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return;
        var webRoot = string.IsNullOrWhiteSpace(env.WebRootPath)
            ? Path.Combine(env.ContentRootPath, "wwwroot")
            : env.WebRootPath;

        var fullPath = Path.Combine(webRoot,
            imagePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    public static string? ToImageUrl(HttpRequest request, string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return null;
        var trimmed = imagePath.Trim();
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }
        if (!request.Host.HasValue) return trimmed;
        return $"{request.Scheme}://{request.Host}{request.PathBase}{(trimmed.StartsWith('/') ? trimmed : "/" + trimmed)}";
    }
}
