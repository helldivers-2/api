using Helldivers.Core.Contracts;
using Helldivers.Core.Contracts.Collections;

namespace Helldivers.Core.Storage;

/// <summary>
/// Base class for <see cref="IStore{T}" />
/// </summary>
public abstract class StoreBase<T> : IStore<T> where T : class
{
    private volatile T _state = null!;
    private readonly TaskCompletionSource _syncState = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Updates the state of the store with the new value.
    /// </summary>
    public virtual ValueTask SetStore(T value)
    {
        _state = value;
        _syncState.TrySetResult();

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public virtual async Task<T> Get(CancellationToken cancellationToken = default)
    {
        // Fast path: once the first sync completed there is nothing to wait for (avoids allocating a WaitAsync task per call).
        if (_state is { } state)
            return state;

        await _syncState.Task.WaitAsync(cancellationToken);

        return _state;
    }
}

/// <summary>
/// Base class for <see cref="IStore{T, TKey}" />
/// </summary>
public abstract class StoreBase<T, TKey> : IStore<T, TKey> where T : class
{
    private volatile List<T> _state = null!;
    private readonly TaskCompletionSource _syncState = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Updates the state of the store with the new value.
    /// </summary>
    public virtual ValueTask SetStore(List<T> value)
    {
        _state = value;
        _syncState.TrySetResult();

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc />
    public virtual async Task<List<T>> AllAsync(CancellationToken cancellationToken = default)
    {
        // Fast path: once the first sync completed there is nothing to wait for (avoids allocating a WaitAsync task per call).
        if (_state is { } state)
            return state;

        await _syncState.Task.WaitAsync(cancellationToken);

        return _state;
    }

    /// <inheritdoc />
    public virtual async Task<T?> GetAsync(TKey key, CancellationToken cancellationToken = default)
    {
        var state = _state;
        if (state is null)
        {
            await _syncState.Task.WaitAsync(cancellationToken);
            state = _state;
        }

        return state.FirstOrDefault(value => GetAsyncPredicate(value, key));
    }

    /// <summary>
    /// Handles the filter for <see cref="GetAsync" />
    /// </summary>
    protected abstract bool GetAsyncPredicate(T item, TKey key);
}
