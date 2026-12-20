using LangNghe.Core.Cards.HuongUoc;
using LangNghe.Core.Events;

namespace LangNghe.Core.Plugins;

/// <summary>
/// Pure Core Live OCP plugin contract (MI4090 4.6).
/// External DLLs implement this interface and register custom HuongUoc cards or
/// domain event observers without modifying LangNghe.Core or LangNghe.Server.
/// </summary>
public interface ILangNghePlugin
{
    string Name { get; }
    string Version { get; }
    string Description { get; }

    void RegisterCore(HuongUocFactory huongUocFactory, IGameEventBus eventBus);
}
