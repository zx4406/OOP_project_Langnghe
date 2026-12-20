namespace LangNghe.Core.Common.Exceptions;

public class SaveCorruptedException : GameException
{
    public SaveCorruptedException(string message)
        : base(ErrorCode.SaveCorrupted, message)
    {
    }

    public SaveCorruptedException(string message, Exception innerException)
        : base(ErrorCode.SaveCorrupted, message, innerException)
    {
    }
}
