namespace LcmCrdt.Tests.Data;

public class SerializationFakerTests : BaseSerializationTest
{
    private record Pair<T1, T2>(string Text);

    /// <summary>
    /// AutoBogus takes a type's hash code for its key, which is a random number of 26 bits, and gives the second type what it has cached for the first.
    /// </summary>
    [Fact]
    public void TwoTypesWithTheSameHashCode_AreNotMixedUp()
    {
        var (first, second) = FindTypesWithTheSameHashCode();

        Faker.Generate(first).Should().BeOfType(first);
        Faker.Generate(second).Should().BeOfType(second);
    }

    private static (Type, Type) FindTypesWithTheSameHashCode()
    {
        // Among this many, the chance that there are none is less than 1 in a million
        var arguments = typeof(object).Assembly.GetExportedTypes().Where(t => t is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false }).Take(220).ToArray();
        var types = new Dictionary<int, Type>();
        foreach (var type in arguments.SelectMany(a => arguments.Select(b => typeof(Pair<,>).MakeGenericType(a, b))))
        {
            if (!types.TryAdd(type.GetHashCode(), type)) return (types[type.GetHashCode()], type);
        }
        throw new InvalidOperationException("No two types have the same hash code");
    }
}
