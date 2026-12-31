namespace MiniLcm.Exceptions;

public class InvalidWritingSystemIdException(string code)
    : ArgumentException($"Invalid writing system ID '{code}'", nameof(code));
