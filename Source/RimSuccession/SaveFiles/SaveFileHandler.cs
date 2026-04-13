using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using RimSuccession.Core;
using RimSuccession.Networking;
using Verse;

namespace RimSuccession.SaveFiles
{
    /// <summary>
    /// Handles uploading and downloading .rws save files between the local filesystem and the server.
    /// GZip compression is applied transparently by the HTTP layer (server accepts gzip encoding),
    /// so we upload raw bytes here and let Content-Encoding handle wire compression.
    /// SHA-256 is computed on raw bytes for integrity verification.
    /// </summary>
    public static class SaveFileHandler
    {
        /// <summary>
        /// Generate a succession save filename based on the turn number.
        /// </summary>
        public static string SuccessionSaveName(int turnNumber) => $"RimSuccession_Turn_{turnNumber}";

        /// <summary>
        /// Read a save file from RimWorld's saves directory.
        /// </summary>
        public static byte[] ReadSaveFile(string saveName)
        {
            string path = Path.Combine(GenFilePaths.SaveDataFolderPath, "Saves", saveName + ".rws");
            if (!File.Exists(path))
            {
                // Some platforms use different folder layouts.
                path = GenFilePaths.FilePathForSavedGame(saveName);
            }
            if (!File.Exists(path))
            {
                throw new FileNotFoundException($"Save file not found: {path}");
            }
            return File.ReadAllBytes(path);
        }

        /// <summary>
        /// Write a save file into RimWorld's saves directory so the player can load it.
        /// </summary>
        public static string WriteSaveFile(string saveName, byte[] data)
        {
            string path = GenFilePaths.FilePathForSavedGame(saveName);
            File.WriteAllBytes(path, data);
            return path;
        }

        public static string ComputeHash(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                var hashBytes = sha.ComputeHash(data);
                var sb = new System.Text.StringBuilder(hashBytes.Length * 2);
                foreach (var b in hashBytes) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        public static async Task<(long size, string hash)> UploadAsync(string roomId, int turnNumber, byte[] data)
        {
            var api = ConnectionManager.Instance.Api;
            var resp = await api.EndTurnAsync(roomId, data, $"turn-{turnNumber}.rws");
            return (resp.SaveSize, resp.SaveHash);
        }

        public static async Task<byte[]> DownloadAsync(string roomId, string turnId, IProgress<long> progress = null)
        {
            var api = ConnectionManager.Instance.Api;
            return await api.DownloadSaveAsync(roomId, turnId, progress);
        }
    }
}
