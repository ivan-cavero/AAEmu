using System.Net.Http.Json;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Models;
using Microsoft.Extensions.Hosting;
using NLog;

namespace AAEmu.Game.Services;

/// <summary>
/// Reporta al Registry de ArcheaAge (metaserver del launcher) el estado del
/// server y los jugadores online, para la lista de servers con players en vivo.
/// </summary>
public class RegistryHeartbeatService : IHostedService
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();
    private readonly HttpClient _http = new();
    private CancellationTokenSource _cts;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var cfg = AppConfiguration.Instance.Registry;
        if (!cfg.Enabled)
        {
            Logger.Info("Registry heartbeat disabled (Registry.Enabled=false)");
            return Task.CompletedTask;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _ = Task.Run(() => Loop(cfg, _cts.Token), CancellationToken.None);
        Logger.Info($"Registry heartbeat started → {cfg.Url} (every {cfg.IntervalSeconds}s)");
        return Task.CompletedTask;
    }

    private async Task Loop(AppConfiguration.RegistryConfig cfg, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var players = GameConnectionTable.Instance
                    .GetConnections()
                    .Count(c => c.ActiveChar != null);

                var body = new
                {
                    token = cfg.Token,
                    version = cfg.Version,
                    serverId = cfg.ServerId,
                    serverName = cfg.ServerName,
                    status = "online",
                    players,
                    maxPlayers = cfg.MaxPlayers,
                };

                var resp = await _http.PostAsJsonAsync(
                    $"{cfg.Url.TrimEnd('/')}/heartbeat", body, ct);
                if (!resp.IsSuccessStatusCode)
                    Logger.Warn($"Registry heartbeat HTTP {(int)resp.StatusCode}");
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Registry heartbeat failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(cfg.IntervalSeconds), ct);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();
        _http.Dispose();
        return Task.CompletedTask;
    }
}