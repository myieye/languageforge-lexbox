namespace MiniLcm.Models;

/// <summary>An item of a tree. The parent is another object of the same type.</summary>
public interface IHasParent
{
    Guid? ParentId { get; set; }
}
