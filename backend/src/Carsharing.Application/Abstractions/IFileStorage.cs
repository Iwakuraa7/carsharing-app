namespace Carsharing.Application.Abstractions;

/// <summary>Private object storage for uploaded photos (MinIO locally, any S3-compatible store later).</summary>
public interface IFileStorage
{
    Task UploadAsync(string objectKey, Stream content, long length, string contentType, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct = default);
    Task DeleteAsync(string objectKey, CancellationToken ct = default);
}
