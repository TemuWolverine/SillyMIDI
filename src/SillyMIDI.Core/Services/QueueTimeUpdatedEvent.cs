namespace SillyMIDI.Services;

public sealed record QueueTimeUpdatedEvent(string QueueId, double ElapsedTime);
