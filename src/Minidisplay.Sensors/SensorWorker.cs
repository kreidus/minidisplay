using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;

namespace Minidisplay.Sensors;

/// <summary>
/// Lit les capteurs chaque seconde et les publie en lecture seule sur le tube nommé « MinidisplaySensors ».
/// Chaque client reçoit une ligne JSON puis est déconnecté. Aucune commande n'est acceptée.
/// </summary>
public sealed class SensorWorker : BackgroundService
{
    public const string PipeName = "MinidisplaySensors";
    private const int BufferSize = 64 * 1024;       // plus grand qu'une mesure : l'écriture n'attend pas le client

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly ILogger<SensorWorker> _log;
    private volatile byte[] _latest = Encoding.UTF8.GetBytes("{}\n");

    public SensorWorker(ILogger<SensorWorker> log) => _log = log;

    protected override Task ExecuteAsync(CancellationToken stop) =>
        Task.WhenAll(Task.Run(() => PollLoop(stop), stop), Task.Run(() => ServeLoop(stop), stop));

    /// <summary>Un seul thread touche au matériel.</summary>
    private async Task PollLoop(CancellationToken stop)
    {
        SensorReader? reader = null;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                reader ??= new SensorReader(_log);
                var snap = reader.Read();
                _latest = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(snap, Json) + "\n");
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Lecture des capteurs impossible, nouvel essai dans 10 s");
                reader?.Dispose();
                reader = null;
                await Delay(10_000, stop);
                continue;
            }
            await Delay(1000, stop);
        }
        reader?.Dispose();
    }

    private static async Task Delay(int ms, CancellationToken stop)
    {
        try { await Task.Delay(ms, stop); } catch (OperationCanceledException) { }
    }

    private static PipeSecurity BuildSecurity()
    {
        var sec = new PipeSecurity();
        // Le système et les administrateurs gèrent le tube ; tout utilisateur connecté du PC peut le lire
        sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), PipeAccessRights.Read, AccessControlType.Allow));
        // Jamais depuis le réseau
        sec.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return sec;
    }

    private async Task ServeLoop(CancellationToken stop)
    {
        var security = BuildSecurity();
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    PipeName, PipeDirection.Out, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, BufferSize, security);

                await pipe.WaitForConnectionAsync(stop);
                _ = SendAsync(pipe, stop);       // servi à part : le client suivant n'attend pas
                pipe = null;
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Erreur du tube nommé");
                await Delay(500, stop);
            }
            finally { pipe?.Dispose(); }
        }
    }

    /// <summary>
    /// Écrit la mesure puis ferme, sans attendre que le client l'ait lue (les données restent disponibles pour lui).
    /// Un client qui ne lit pas est abandonné au bout de deux secondes.
    /// </summary>
    private async Task SendAsync(NamedPipeServerStream pipe, CancellationToken stop)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
            timeout.CancelAfter(2000);
            await pipe.WriteAsync(_latest, timeout.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException) { /* client parti ou muet */ }
        finally { pipe.Dispose(); }
    }
}
