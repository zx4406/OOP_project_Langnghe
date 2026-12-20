namespace LangNghe.AI.Plugins;

/// <summary>
/// Optional AI plugin contract allowing external DLLs to register new IBotPlayer
/// strategies into BotFactory without modifying LangNghe.AI or LangNghe.Server.
/// </summary>
public interface IBotPlugin
{
    void RegisterBots(BotFactory botFactory);
}
