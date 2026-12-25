using System;
using Microsoft.Win32.SafeHandles;

namespace GstFfmpeg.Models;

public readonly struct CachedSegmentFile : IDisposable
{
    public readonly long Length;
    public readonly SafeFileHandle Handle;

    public CachedSegmentFile(long length, SafeFileHandle handle)
    {
        Length = length;
        Handle = handle;
    }

    public bool IsValid =>
        Length > 0 &&
        Handle is { IsInvalid: false, IsClosed: false };

    public void Dispose()
    {
        Handle?.Dispose();
    }
}
