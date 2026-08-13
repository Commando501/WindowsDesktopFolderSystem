using DesktopFolders.Core.Domain;
using DesktopFolders.Core.Persistence;

namespace DesktopFolders.App.Services;

public sealed class LibrarySaveCoordinator : IAsyncDisposable
{
    private readonly JsonLibraryStore _store;
    private readonly string _libraryPath;
    private readonly TimeSpan _debounce;
    private readonly object _sync = new();
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private DesktopLibrary? _pending;
    private CancellationTokenSource? _delayCancellation;
    private bool _disposed;

    public LibrarySaveCoordinator(JsonLibraryStore store, string libraryPath, TimeSpan? debounce = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryPath);
        _libraryPath = libraryPath;
        _debounce = debounce ?? TimeSpan.FromMilliseconds(350);
    }

    public event Action<Exception>? SaveFailed;

    public void RequestSave(DesktopLibrary snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        CancellationTokenSource delayCancellation;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _pending = snapshot;
            _delayCancellation?.Cancel();
            _delayCancellation?.Dispose();
            _delayCancellation = new();
            delayCancellation = _delayCancellation;
        }
        _ = SaveAfterDelayAsync(delayCancellation.Token);
    }

    public async Task FlushAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            _delayCancellation?.Cancel();
        }

        while (true)
        {
            DesktopLibrary? snapshot;
            await _saveGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                lock (_sync)
                {
                    snapshot = _pending;
                    _pending = null;
                }
                if (snapshot is null)
                {
                    return;
                }
                await _store.SaveAsync(_libraryPath, snapshot, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _saveGate.Release();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _delayCancellation?.Cancel();
        }

        await FlushAsync().ConfigureAwait(false);
        lock (_sync)
        {
            _delayCancellation?.Dispose();
            _delayCancellation = null;
        }
        _saveGate.Dispose();
    }

    private async Task SaveAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(_debounce, cancellationToken).ConfigureAwait(false);
            await FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            SaveFailed?.Invoke(exception);
        }
    }
}
