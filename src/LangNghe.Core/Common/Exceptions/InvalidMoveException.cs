namespace LangNghe.Core.Common.Exceptions;

public class InvalidMoveException : GameException
{
    public InvalidMoveException(ErrorCode errorCode, string message)
        : base(errorCode, message)
    {
    }
}
