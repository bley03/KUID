using System;
using System.IO;
using System.Linq;
using KUID.Models;
using KUID.Services;
using Xunit;

namespace KUID.Tests
{
    /// <summary>StorageService usa estado estático (una carpeta raíz): estas pruebas no pueden correr en paralelo.</summary>
    [CollectionDefinition("Storage", DisableParallelization = true)]
    public class StorageCollection { }

    /// <summary>Cada prueba trabaja en una carpeta temporal propia; jamás toca %AppData% real.</summary>
    public abstract class StorageTestBase : IDisposable
    {
        protected string Root { get; }

        protected StorageTestBase()
        {
            Root = Path.Combine(Path.GetTempPath(), "kuid-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
            Logger.SetFolderForTesting(Path.Combine(Root, "logs"));
            StorageService.SetRootFolderForTesting(Path.Combine(Root, "data"));
        }

        public void Dispose()
        {
            StorageService.SetRootFolderForTesting(null);
            try { Directory.Delete(Root, true); }
            catch (IOException) { /* limpieza best-effort de un directorio temporal */ }
            catch (UnauthorizedAccessException) { /* idem */ }
        }

        protected static FenceData Fence(string title, double x = 100, double y = 100) =>
            new FenceData { Title = title, X = x, Y = y };

        protected static string[] BackupFiles(string pattern) =>
            Directory.Exists(StorageService.BackupFolder)
                ? Directory.GetFiles(StorageService.BackupFolder, pattern)
                : Array.Empty<string>();

        protected static void WriteRaw(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }
    }
}
