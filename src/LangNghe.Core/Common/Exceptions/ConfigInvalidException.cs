namespace LangNghe.Core.Common.Exceptions;

public class ConfigInvalidException : GameException
{
    public ConfigInvalidException(string message)
        : base(ErrorCode.InvalidConfig, message)
    {
    }

    public ConfigInvalidException(string message, Exception innerException)
        : base(ErrorCode.InvalidConfig, message, innerException)
    {
    }
}
