using System.IO;
using System.IO.Pipes;
using System.Text.Json;

namespace Minidisplay.Services;

/// <summary>Températures reçues du service « MinidisplaySensors » (lecture seule).</summary>
public sealed record SensorData(double? CpuTempC, double? GpuTempC, double? GpuHotspotC);

/// <summary>
/// Lit les températures publiées par le service Minidisplay.Sensors (qui, lui, tourne en administrateur).
/// Minidisplay reste en mode normal. Si le service n'est pas installé, tout reste à null (affichage grisé).
/// </summary>
public sealed class SensorClient
{
    private const string PipeName = "MinidisplaySensors";
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private DateTime _nextTry = DateTime.MinValue;
    private SensorData? _last;
    private DateTime _lastOk = DateTime.MinValue;

    private sealed class Dto
    {
        public DateTime TimeUtc { get; set; }
        public double? CpuTempC { get; set; }
        public double? GpuTempC { get; set; }
        public double? GpuHotspotC { get; set; }
    }

    /// <summary>Dernières températures connues, ou null si le service est absent ou ne répond plus.</summary>
    public SensorData? Read()
    {
        // Service absent : on ne réessaie que toutes les 5 s pour ne pas attendre à chaque mesure
        if (DateTime.UtcNow >= _nextTry)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.In, PipeOptions.Asynchronous);
                pipe.Connect(250);
                using var reader = new StreamReader(pipe);
                using var timeout = new CancellationTokenSource(500);      // un serveur muet ne doit pas figer la tuile
                var line = reader.ReadLineAsync(timeout.Token).AsTask().GetAwaiter().GetResult();
                var dto = JsonSerializer.Deserialize<Dto>(line ?? "{}", Json);

                if (dto != null && (DateTime.UtcNow - dto.TimeUtc).TotalSeconds < 5)
                {
                    _last = new SensorData(Valid(dto.CpuTempC), Valid(dto.GpuTempC), Valid(dto.GpuHotspotC));
                    _lastOk = DateTime.UtcNow;
                }
            }
            catch
            {
                _nextTry = DateTime.UtcNow.AddSeconds(5);
            }
        }

        // Pas de mesure fraîche depuis 10 s (service arrêté, PC en veille…) : on grise
        return (DateTime.UtcNow - _lastOk).TotalSeconds < 10 ? _last : null;
    }

    private static double? Valid(double? v) => v is > 0 and < 150 ? v : null;
}
