using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using VMVault.Core.Model;
using VMVault.Infrastructure;
using VMVault.Security;

namespace VMVault.App.Services;

/// <summary>Single owner of the unlocked vault and its decrypted (non-secret) records.</summary>
public sealed class VaultService(AppPaths paths)
{
    VaultStore? _store;

    public List<Machine> Machines { get; private set; } = new();
    public List<Credential> Credentials { get; private set; } = new();
    public List<Category> Categories { get; private set; } = new();

    public bool IsUnlocked => _store is { IsLocked: false };
    public bool Exists => VaultStore.Exists(paths.VaultFile);
    public UnlockThrottle Throttle { get; } = new();
    public string FilePath => paths.VaultFile;

    public event Action? Unlocked;
    public event Action? Locked;
    public event Action? DataChanged;

    VaultStore Store => _store is { IsLocked: false } s ? s : throw new VaultLockedException();

    public Task CreateAsync(SecureString password) => WithPassword(password, async pw =>
    {
        var store = await Task.Run(() => VaultStore.Create(paths.VaultFile, pw));
        store.SaveMany(VaultStore.KindCategory, Category.Defaults.Select(n => new Category { Name = n }).Select(c => (c.Id, c)));
        Attach(store);
    });

    public Task UnlockAsync(SecureString password) => WithPassword(password, async pw => Attach(await Task.Run(() => VaultStore.Open(paths.VaultFile, pw))));

    void Attach(VaultStore store)
    {
        _store = store;
        Reload();
        Unlocked?.Invoke();
    }

    public void Reload()
    {
        Machines = Store.Load<Machine>(VaultStore.KindMachine);
        Credentials = Store.Load<Credential>(VaultStore.KindCredential);
        Categories = Store.Load<Category>(VaultStore.KindCategory).OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public void Lock()
    {
        if (_store is null) return;
        _store.Lock();
        _store = null;
        Machines = new(); Credentials = new(); Categories = new();
        Locked?.Invoke();
    }

    // ---------------- persistence ----------------

    public void Save(Machine m)
    {
        Store.Save(VaultStore.KindMachine, m.Id, m);
        if (!Machines.Contains(m)) Machines.Add(m);
        DataChanged?.Invoke();
    }

    public void SaveMachines(IEnumerable<Machine> ms)
    {
        Store.SaveMany(VaultStore.KindMachine, ms.Select(m => (m.Id, m)));
        DataChanged?.Invoke();
    }

    /// <summary>Deletes the machine and its credentials (explicit user action only).</summary>
    public void Delete(Machine m)
    {
        foreach (var c in Credentials.Where(c => c.MachineId == m.Id).ToList()) Delete(c, notify: false);
        Store.Delete(VaultStore.KindMachine, m.Id);
        Machines.Remove(m);
        DataChanged?.Invoke();
    }

    public void Save(Credential c)
    {
        c.ModifiedUtc = DateTime.UtcNow;
        Store.Save(VaultStore.KindCredential, c.Id, c);
        if (!Credentials.Contains(c)) Credentials.Add(c);
        DataChanged?.Invoke();
    }

    public void Delete(Credential c, bool notify = true)
    {
        Store.Delete(VaultStore.KindCredential, c.Id);
        Credentials.Remove(c);
        if (notify) DataChanged?.Invoke();
    }

    public void Save(Category c)
    {
        Store.Save(VaultStore.KindCategory, c.Id, c);
        if (!Categories.Contains(c)) Categories.Add(c);
        DataChanged?.Invoke();
    }

    public void Delete(Category c)
    {
        foreach (var m in Machines.Where(m => m.CategoryId == c.Id)) m.CategoryId = c.ParentId;
        foreach (var sub in Categories.Where(x => x.ParentId == c.Id)) { sub.ParentId = c.ParentId; Store.Save(VaultStore.KindCategory, sub.Id, sub); }
        SaveMachines(Machines.Where(m => m.CategoryId == c.ParentId));
        Store.Delete(VaultStore.KindCategory, c.Id);
        Categories.Remove(c);
        DataChanged?.Invoke();
    }

    // ---------------- secrets ----------------

    /// <summary>Sets a new password, moving the previous one to the encrypted history.</summary>
    public void SetPassword(Credential c, char[] newPassword)
    {
        try
        {
            if (!c.Password.IsEmpty) c.History.Insert(0, new PasswordHistoryEntry(c.Password, DateTime.UtcNow));
            if (c.History.Count > 20) c.History.RemoveRange(20, c.History.Count - 20);
            c.Password = Store.Seal(newPassword, VaultStore.PasswordContext(c.Id));
            c.PasswordFingerprint = newPassword.Length == 0 ? null : Store.Fingerprint(newPassword);
            c.PasswordStrength = newPassword.Length == 0 ? null : (int)PasswordStrength.Evaluate(newPassword).Level;
        }
        finally { Array.Clear(newPassword); }
    }

    public void SetNotes(Credential c, char[] notes)
    {
        try { c.PrivateNotes = Store.Seal(notes, VaultStore.NotesContext(c.Id)); }
        finally { Array.Clear(notes); }
    }

    /// <summary>Caller must Array.Clear the result.</summary>
    public char[] RevealPassword(Credential c) => Store.Reveal(c.Password, VaultStore.PasswordContext(c.Id));
    public char[] RevealPassword(Credential c, PasswordHistoryEntry h) => Store.Reveal(h.Password, VaultStore.PasswordContext(c.Id));
    public char[] RevealNotes(Credential c) => Store.Reveal(c.PrivateNotes, VaultStore.NotesContext(c.Id));

    public int ReuseCount(Credential c) => c.PasswordFingerprint is null ? 0 : Credentials.Count(x => x != c && x.PasswordFingerprint == c.PasswordFingerprint);

    // ---------------- maintenance ----------------

    public Task ChangeMasterPasswordAsync(SecureString current, SecureString next) =>
        WithPassword(current, cur => WithPassword(next, nxt => Task.Run(() => Store.ChangeMasterPassword(cur, nxt))));

    public Task BackupToAsync(string file) => Task.Run(() => Store.BackupTo(file));

    public Task<(int, int, int)> VerifyBackupAsync(string file, SecureString password) =>
        WithPasswordResult(password, pw => Task.Run(() => VaultStore.Verify(file, pw)));

    /// <summary>Verifies the backup, saves a safety copy of the current vault, then replaces it. Vault ends locked.</summary>
    public async Task<string> RestoreAsync(string backupFile, SecureString backupPassword, string safetyDir)
    {
        await VerifyBackupAsync(backupFile, backupPassword);
        Directory.CreateDirectory(safetyDir);
        var safety = Path.Combine(safetyDir, $"antes-de-restaurar-{DateTime.Now:yyyyMMdd-HHmmss}.vmvbak");
        if (IsUnlocked) await BackupToAsync(safety);
        else File.Copy(paths.VaultFile, safety);
        Lock();
        var tmp = paths.VaultFile + ".restore";
        File.Copy(backupFile, tmp, overwrite: true);
        File.Move(tmp, paths.VaultFile, overwrite: true);
        return safety;
    }

    // ---------------- master password plumbing ----------------

    static async Task WithPassword(SecureString s, Func<byte[], Task> action)
    {
        var bytes = ToUtf8(s);
        try { await action(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    static async Task<T> WithPasswordResult<T>(SecureString s, Func<byte[], Task<T>> action)
    {
        var bytes = ToUtf8(s);
        try { return await action(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    /// <summary>SecureString → pinned UTF-8 bytes without creating a managed string.</summary>
    public static byte[] ToUtf8(SecureString s)
    {
        var chars = GC.AllocateArray<char>(s.Length, pinned: true);
        var ptr = Marshal.SecureStringToGlobalAllocUnicode(s);
        try
        {
            Marshal.Copy(ptr, chars, 0, s.Length);
            var bytes = GC.AllocateArray<byte>(Encoding.UTF8.GetByteCount(chars), pinned: true);
            Encoding.UTF8.GetBytes(chars, bytes);
            return bytes;
        }
        finally
        {
            Marshal.ZeroFreeGlobalAllocUnicode(ptr);
            Array.Clear(chars);
        }
    }

    public static char[] ToChars(SecureString s)
    {
        var chars = new char[s.Length];
        var ptr = Marshal.SecureStringToGlobalAllocUnicode(s);
        try { Marshal.Copy(ptr, chars, 0, s.Length); return chars; }
        finally { Marshal.ZeroFreeGlobalAllocUnicode(ptr); }
    }
}
