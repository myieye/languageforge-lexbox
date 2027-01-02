namespace LcmCrdt;

/// <summary>The message is shown to the user</summary>
public class ProjectUpgradeFailedException(Exception innerException) : Exception(
    "This project can't sync, because it couldn't be updated for this version of FieldWorks Lite. Your changes are kept on this device. " +
    "Close FieldWorks Lite, make sure that there is enough free storage, and start it again.", innerException);
