using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;

namespace FilaCero.Mobile.Services;

internal sealed class MauiSessionStorage : ISessionStorage
{
    public Task<string?> ReadAsync(string key) => SecureStorage.Default.GetAsync(key);
    public Task WriteAsync(string key, string value) => SecureStorage.Default.SetAsync(key, value);
    public void Remove(string key) => SecureStorage.Default.Remove(key);
    public void Dispatch(Action action) => MainThread.BeginInvokeOnMainThread(action);
}
