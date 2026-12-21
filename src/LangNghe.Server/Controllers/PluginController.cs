using LangNghe.AI;
using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Server.Application;
using LangNghe.Server.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace LangNghe.Server.Controllers;

[ApiController]
[Route("api/plugins")]
public sealed class PluginController : ControllerBase
{
    private readonly PluginLoadResult _loadResult;
    private readonly HuongUocFactory _huongUocFactory;
    private readonly BotFactory _botFactory;

    public PluginController(
        PluginLoadResult loadResult,
        HuongUocFactory huongUocFactory,
        BotFactory botFactory)
    {
        _loadResult = loadResult ?? throw new ArgumentNullException(nameof(loadResult));
        _huongUocFactory = huongUocFactory ?? throw new ArgumentNullException(nameof(huongUocFactory));
        _botFactory = botFactory ?? throw new ArgumentNullException(nameof(botFactory));
    }

    [HttpGet]
    public ActionResult<PluginStatusDto> GetPlugins() =>
        Ok(new PluginStatusDto(
            LoadedPlugins: _loadResult.LoadedPlugins,
            Errors: _loadResult.Errors,
            RegisteredHuongUocCount: _huongUocFactory.RegisteredKeys.Count,
            RegisteredBotStrategies: _botFactory.RegisteredKeys.OrderBy(k => k, StringComparer.Ordinal).ToArray()));
}
