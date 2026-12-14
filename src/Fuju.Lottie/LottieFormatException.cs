namespace Fuju.Lottie;

/// <summary>The data is not a Lottie animation: it is not JSON, or lacks what every animation has (layers, a frame rate, an out point and a size).</summary>
public sealed class LottieFormatException : Exception
{
    /// <summary>Creates the exception with a message.</summary>
    public LottieFormatException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception with a message and the error that caused it.</summary>
    public LottieFormatException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
