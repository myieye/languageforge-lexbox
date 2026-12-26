namespace FwDataMiniLcmBridge.Api;

public class MissingWritingSystemException(string code) : InvalidOperationException(
    $"The FieldWorks project uses the writing system '{code}', but its settings file '{code}.ldml' is missing or damaged. Please contact support.");
