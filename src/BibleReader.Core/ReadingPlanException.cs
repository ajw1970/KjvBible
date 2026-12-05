namespace BibleReader.Core;

public sealed class ReadingPlanException : Exception
{
    public ReadingPlanException(string message) : base(message)
    {
    }

    public ReadingPlanException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
