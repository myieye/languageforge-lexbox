namespace FwLiteProjectSync;

public class WritingSystemCodeException(string code, string fwCode) : InvalidOperationException(
    $"FieldWorks Lite has the writing system '{code}', but its code in FieldWorks is '{fwCode}'. The sync changed nothing, because text could be lost. Please contact support.");
