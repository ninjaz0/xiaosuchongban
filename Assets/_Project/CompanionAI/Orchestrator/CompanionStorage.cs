using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace Xiaosu.CompanionAI.Orchestrator
{
    /// <summary>A service owns its store. Commit replaces all supplied documents as one recoverable change.</summary>
    public interface ICompanionStorage : IDisposable
    {
        void Open(CancellationToken token);
        string Read(string name, CancellationToken token);
        void BackUpCorrupt(string name, CancellationToken token);
        void Commit(IReadOnlyDictionary<string, string> documents, bool clearBackups, CancellationToken token);
    }

    internal sealed class CompanionFileStorage : ICompanionStorage
    {
        private readonly string directory;
        private readonly string staging;
        private readonly string pending;
        private FileStream lease;
        private bool disposed;
        private const string ClearBackups = "clear-backups";

        internal CompanionFileStorage(string directory)
        {
            this.directory = directory;
            staging = Path.Combine(directory, ".companion-staging");
            pending = Path.Combine(directory, ".companion-pending");
        }

        public void Open(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (disposed) throw new ObjectDisposedException(nameof(CompanionFileStorage));
            Directory.CreateDirectory(directory);
            lease ??= new FileStream(Path.Combine(directory, ".companion-lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.None);
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
            FinishPending();
        }

        public string Read(string name, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try { return CompanionJson.ReadFile(Path.Combine(directory, name), token); }
            catch (FileNotFoundException) { return null; }
        }

        public void BackUpCorrupt(string name, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var path = Path.Combine(directory, name);
            File.Move(path, path + ".corrupt-" + Guid.NewGuid().ToString("N"));
        }

        public void Commit(IReadOnlyDictionary<string, string> documents, bool clearBackups, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (Directory.Exists(pending))
                throw new IOException("请重新打开本地档案以恢复上一次保存。");
            Directory.CreateDirectory(staging);
            try
            {
                foreach (var document in documents)
                {
                    byte[] bytes = CompanionJson.Utf8.GetBytes(document.Value);
                    using var file = new FileStream(Path.Combine(staging, document.Key), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    for (int offset = 0; offset < bytes.Length; offset += 16384)
                    {
                        token.ThrowIfCancellationRequested();
                        file.Write(bytes, offset, Math.Min(16384, bytes.Length - offset));
                    }
                    file.Flush(true);
                }
                if (clearBackups) File.WriteAllBytes(Path.Combine(staging, ClearBackups), Array.Empty<byte>());
                token.ThrowIfCancellationRequested();
                // The rename is the commit point. Finish even if cancelled afterwards. On a crash Open replays the rest.
                Directory.Move(staging, pending);
                FinishPending();
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        private void FinishPending()
        {
            if (!Directory.Exists(pending)) return;
            foreach (var name in CompanionData.FileNames)
            {
                string staged = Path.Combine(pending, name);
                if (!File.Exists(staged)) continue;
                string live = Path.Combine(directory, name);
                if (File.Exists(live)) File.Replace(staged, live, null);
                else File.Move(staged, live);
            }
            string reset = Path.Combine(pending, ClearBackups);
            if (File.Exists(reset))
            {
                foreach (var name in CompanionData.FileNames)
                    foreach (var file in Directory.EnumerateFiles(directory, name + ".corrupt-*")) File.Delete(file);
                File.Delete(reset);
            }
            Directory.Delete(pending);
        }

        public void Dispose()
        {
            disposed = true;
            lease?.Dispose();
            lease = null;
        }
    }
}
