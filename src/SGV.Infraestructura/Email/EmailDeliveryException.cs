namespace SGV.Infraestructura.Email;

/// <summary>
/// Raised when the SMTP transport fails to deliver a message.
/// </summary>
/// <remarks>
/// Wraps the provider-specific failures (MailKit protocol/authentication
/// errors, socket and TLS errors) behind a single type so the application
/// layer can react to a delivery failure without taking a dependency on the
/// mail library.
/// </remarks>
public sealed class EmailDeliveryException : Exception
{
    /// <summary>
    /// Initializes a new instance with the supplied message.
    /// </summary>
    public EmailDeliveryException(string message)
        : base(message)
    {
    }

    /// <summary>
    /// Initializes a new instance with the supplied message and cause.
    /// </summary>
    public EmailDeliveryException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
