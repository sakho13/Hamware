using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

/// <summary>手動・自動スロットで共用するローカル保存。呼び出し元が成功時だけゲームを差し替える。</summary>
public static class GameSave
{
    private const int DigestBytes = 32;
    private const int MaxBytes = 32 * 1024 * 1024;

    public static bool TryWrite(string path, GameSimulation game, bool reportOpen, out string error)
    {
        try
        {
            byte[] payload = CampaignJournal.ValidateForSave(game, reportOpen);
            if (payload.Length > MaxBytes) throw new InvalidDataException("保存できる容量を超えています。");
            WriteAtomically(Path.GetFullPath(path), payload);
            error = null;
            return true;
        }
        catch (Exception ex) when (IsSaveError(ex))
        {
            error = "保存できませんでした。" + Describe(ex);
            return false;
        }
    }

    public static bool TryRead(string path, out GameSimulation game, out bool reportOpen, out string error)
    {
        game = null;
        reportOpen = false;
        try
        {
            byte[] payload = ReadChecked(path);
            var restored = CampaignJournal.Restore(payload, out bool open);
            game = restored;
            reportOpen = open;
            error = null;
            return true;
        }
        catch (Exception ex) when (IsSaveError(ex))
        {
            error = "読み込めませんでした。" + Describe(ex);
            return false;
        }
    }

    // 元ファイルには直接書かない。置換に対応しない環境でも削除してから再作成することはしない。
    private static void WriteAtomically(string path, byte[] payload)
    {
        string directory = Path.GetDirectoryName(path);
        Directory.CreateDirectory(directory);
        string staging = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
        using var sha = SHA256.Create();
        byte[] checksum = sha.ComputeHash(payload);
        bool created = false;
        try
        {
            using (var file = new FileStream(staging, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                file.Write(payload, 0, payload.Length);
                file.Write(checksum, 0, checksum.Length);
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(staging, path, null);
            else File.Move(staging, path);
            created = false;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(staging); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static byte[] ReadChecked(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var input = new BinaryReader(file);
        long length = file.Length - DigestBytes;
        if (length < 1 || length > MaxBytes) throw new InvalidDataException("ファイルサイズが不正です。");
        byte[] data = input.ReadBytes((int)length);
        using var sha = SHA256.Create();
        if (!sha.ComputeHash(data).SequenceEqual(input.ReadBytes(DigestBytes)))
            throw new InvalidDataException("セーブデータが破損しています。");
        return data;
    }

    private static bool IsSaveError(Exception ex) =>
        ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
        ex is ArgumentException || ex is InvalidOperationException || ex is NotSupportedException ||
        ex is OverflowException || ex is CryptographicException || ex is System.Security.SecurityException;

    private static string Describe(Exception ex)
    {
        if (ex is FileNotFoundException || ex is DirectoryNotFoundException) return "セーブデータがありません。";
        if (ex is InvalidDataException) return ex.Message;
        if (ex is EndOfStreamException) return "セーブデータが途中で切れています。";
        if (ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)
            return "保存先の空き容量とアクセス権を確認してください。";
        return "データの形式またはゲームの状態を確認してください。";
    }
}
