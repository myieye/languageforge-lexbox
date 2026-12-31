using System.Reflection;
using FluentValidation;
using MiniLcm.SyncHelpers;
using MiniLcm.Wrappers;
using Moq;

namespace MiniLcm.Tests;

public class VariantWrapperTests
{
    private readonly Mock<IMiniLcmApi> _inner = new();
    private readonly IMiniLcmApi _api;
    private readonly Entry _a = NewEntry();
    private readonly Entry _b = NewEntry();
    private readonly Entry _c = NewEntry();

    public VariantWrapperTests()
    {
        _api = TestMiniLcmWrappers.CreateUserFacingWrappers().Apply(_inner.Object, null!);
        foreach (var entry in new[] { _a, _b, _c })
            _inner.Setup(api => api.GetEntry(entry.Id)).ReturnsAsync(entry);
    }

    private static Entry NewEntry() => new() { Id = Guid.NewGuid(), LexemeForm = { ["en"] = "test" } };

    private static ComplexFormComponent Component(Entry complexForm, Entry component) =>
        ComplexFormComponent.FromEntries(complexForm, component);

    public static TheoryData<string> VariantWrites() =>
    [
        ..typeof(IMiniLcmWriteApi).GetMethods().Where(m => m.Name.Contains("Variant")).Select(m => m.ToString()!)
    ];

    [Theory]
    [MemberData(nameof(VariantWrites))]
    public async Task EveryVariantWriteReachesTheApi(string signature)
    {
        var method = typeof(IMiniLcmWriteApi).GetMethods().Single(m => m.ToString() == signature);
        var variant = Variant.FromEntries(_a, _b);
        var args = method.GetParameters().Select(p => Argument(p, variant)).ToArray();

        await (Task)method.Invoke(_api, args)!;

        _inner.Invocations.Where(i => i.Method == method).Should().ContainSingle();
    }

    private static object? Argument(ParameterInfo parameter, Variant variant)
    {
        if (parameter.ParameterType == typeof(Guid)) return Guid.NewGuid();
        if (parameter.ParameterType == typeof(Variant)) return variant;
        if (parameter.ParameterType == typeof(VariantType)) return new VariantType { Id = Guid.NewGuid(), Name = new() { ["en"] = "test" } };
        if (parameter.ParameterType == typeof(BetweenPosition)) return new BetweenPosition(null, null);
        if (parameter.ParameterType == typeof(UpdateObjectInput<Variant>)) return new UpdateObjectInput<Variant>().Set(v => v.HideMinorEntry, true);
        if (parameter.ParameterType == typeof(UpdateObjectInput<VariantType>)) return new UpdateObjectInput<VariantType>().Set(t => t.Name["en"], "test");
        if (parameter.ParameterType == typeof(IMiniLcmApi)) return null;
        throw new NotSupportedException(parameter.ToString());
    }

    [Fact]
    public async Task CreateVariant_LoopWithAComponent_Throws()
    {
        _b.Components = [Component(_b, _c)];
        await FluentActions.Awaiting(() => _api.CreateVariant(Variant.FromEntries(_c, _b)))
            .Should().ThrowAsync<ValidationException>().WithMessage("*loop*");
        _inner.Verify(api => api.CreateVariant(It.IsAny<Variant>()), Times.Never);
    }

    [Fact]
    public async Task CreateComplexFormComponent_LoopWithAVariant_Throws()
    {
        _b.VariantOf = [Variant.FromEntries(_b, _c, Guid.NewGuid())];
        await FluentActions.Awaiting(() => _api.CreateComplexFormComponent(Component(_c, _b)))
            .Should().ThrowAsync<ValidationException>().WithMessage("*loop*");
    }

    [Fact]
    public async Task UpdateEntry_NewVariantThatMakesALoop_Throws()
    {
        _b.VariantOf = [Variant.FromEntries(_b, _a)];
        await FluentActions.Awaiting(() => _api.UpdateEntry(_a, _a with { VariantOf = [Variant.FromEntries(_a, _b)] }))
            .Should().ThrowAsync<ValidationException>().WithMessage("*loop*");
    }

    [Fact]
    public async Task UpdateEntry_TurningAComponentIntoAVariantTheOtherWay_IsAllowed()
    {
        _a.Components = [Component(_a, _b)];
        _b.ComplexForms = [Component(_a, _b)];
        await _api.UpdateEntry(_a, _a with { Components = [], Variants = [Variant.FromEntries(_b, _a)] });
        _inner.Verify(api => api.UpdateEntry(It.IsAny<Entry>(), It.IsAny<Entry>(), It.IsAny<IMiniLcmApi>(), false), Times.Once);
    }

    [Fact]
    public async Task CreateEntry_VariantOfAndMainOfTheSameEntry_Throws()
    {
        var entry = NewEntry();
        entry.VariantOf = [Variant.FromEntries(entry, _a)];
        entry.Variants = [Variant.FromEntries(_a, entry)];
        await FluentActions.Awaiting(() => _api.CreateEntry(entry))
            .Should().ThrowAsync<ValidationException>().WithMessage("*loop*");
    }

    [Fact]
    public async Task SubmitCreateVariant_LeavesLoopsToTheApi()
    {
        _b.VariantOf = [Variant.FromEntries(_b, _a)];
        await _api.SubmitCreateVariant(Variant.FromEntries(_a, _b));
        _inner.Verify(api => api.SubmitCreateVariant(It.IsAny<Variant>()), Times.Once);
    }

    [Fact]
    public async Task CreateVariant_SenseOfAnotherEntry_Throws()
    {
        var sense = new Sense { Id = Guid.NewGuid(), EntryId = _c.Id };
        _inner.Setup(api => api.GetSense(sense.Id)).ReturnsAsync(sense);
        await FluentActions.Awaiting(() => _api.CreateVariant(Variant.FromEntries(_a, _b, sense.Id)))
            .Should().ThrowAsync<ValidationException>().WithMessage($"*{_c.Id}*");
    }

    [Fact]
    public async Task UpdateVariant_ToAnotherEntry_Throws()
    {
        await FluentActions.Awaiting(() => _api.UpdateVariant(Variant.FromEntries(_a, _b), Variant.FromEntries(_a, _c)))
            .Should().ThrowAsync<ValidationException>();
    }
}
