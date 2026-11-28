using Lernkicker.Application;
using Lernkicker.Application.Ports;

namespace Lernkicker.Commons;

/// <summary>When Lernkicker:Commons:Enabled is false: Commons is never asked.</summary>
public sealed class NoPhotoArchive : IPhotoArchive
{
    public Task<Result<IReadOnlyList<PhotoInfo>>> SearchAsync(string query, int limit, bool photosOnly, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<IReadOnlyList<PhotoInfo>>>(AppError.Invalid(ErrorCodes.PhotoUnreachable));

    public Task<Result<PhotoDownload>> GetAsync(string title, int width, CancellationToken cancellationToken = default) =>
        Task.FromResult<Result<PhotoDownload>>(AppError.Invalid(ErrorCodes.PhotoUnreachable));
}
