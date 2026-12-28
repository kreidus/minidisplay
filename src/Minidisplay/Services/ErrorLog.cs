using System.IO;

namespace Minidisplay.Services;

/// <summary>Journal des erreurs imprévues : %APPDATA%\Minidisplay\erreurs.log (remis à zéro au-delà de 200 Ko).</summary>
public static class ErrorLog
{
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Minidisplay", "erreurs.log");

    public static void Write(string context, Exception? ex = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 200_000) File.Delete(FilePath);
            File.AppendAllText(FilePath, $"{DateTime.Now:O} {context}{(ex == null ? "" : Environment.NewLine + ex)}{Environment.NewLine}");
        }
        catch { /* le journal est facultatif */ }
    }
}
