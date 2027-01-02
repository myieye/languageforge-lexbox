using FwLiteShared.Events;
using MiniLcm.Models;
using MiniLcm.Project;

namespace FwLiteShared.Services;

public class SaveFailureNotifier(GlobalEventBus globalEventBus) : ISaveFailureListener
{
    public void SaveFailed(IProjectIdentifier project) => globalEventBus.PublishEvent(new UserNotificationEvent(
        $"Your last changes to the FieldWorks project \"{project.Name}\" were not saved",
        UserNotificationType.Error,
        description: "Its file couldn't be written. Maybe the disk is full, or another program has changed the file. They are not saved later either: copy what you need, close the project, and check it after you open it again."));
}
