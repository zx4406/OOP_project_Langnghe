namespace LangNghe.Core.Common;

public interface IRng
{
    int Next(int maxExclusive);
    int Next(int minInclusive, int maxExclusive);
    IRng Clone();
}
