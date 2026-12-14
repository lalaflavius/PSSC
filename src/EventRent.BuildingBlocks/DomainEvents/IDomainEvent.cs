namespace EventRent.BuildingBlocks.DomainEvents;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
