using Carsharing.Application.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;

namespace Carsharing.Infrastructure.Storage;

public class StorageSettings
{
    public const string SectionName = "Storage";

    public string Endpoint { get; set; } = "localhost:9000";
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public bool UseSsl { get; set; }
    public string Bucket { get; set; } = "carsharing-private";
}

public class MinioFileStorage(IMinioClient minio, IOptions<StorageSettings> options) : IFileStorage
{
    private readonly string _bucket = options.Value.Bucket;

    public async Task UploadAsync(string objectKey, Stream content, long length, string contentType, CancellationToken ct = default)
    {
        await minio.PutObjectAsync(new PutObjectArgs()
            .WithBucket(_bucket)
            .WithObject(objectKey)
            .WithStreamData(content)
            .WithObjectSize(length)
            .WithContentType(contentType), ct);
    }

    public async Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct = default)
    {
        var buffer = new MemoryStream();
        await minio.GetObjectAsync(new GetObjectArgs()
            .WithBucket(_bucket)
            .WithObject(objectKey)
            .WithCallbackStream((stream, token) => stream.CopyToAsync(buffer, token)), ct);
        buffer.Position = 0;
        return buffer;
    }

    public async Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        await minio.RemoveObjectAsync(new RemoveObjectArgs().WithBucket(_bucket).WithObject(objectKey), ct);
    }
}

/// <summary>Creates the private bucket on startup if it doesn't exist yet.</summary>
public class EnsureBucketHostedService(
    IMinioClient minio,
    IOptions<StorageSettings> options,
    ILogger<EnsureBucketHostedService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        var bucket = options.Value.Bucket;
        try
        {
            if (!await minio.BucketExistsAsync(new BucketExistsArgs().WithBucket(bucket), ct))
                await minio.MakeBucketAsync(new MakeBucketArgs().WithBucket(bucket), ct);
        }
        catch (Exception ex)
        {
            // Don't stop the whole API: everything except document uploads still works without storage.
            logger.LogError(ex, "Could not reach object storage at {Endpoint}. Is `docker compose up` running?",
                options.Value.Endpoint);
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
