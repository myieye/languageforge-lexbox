using System.Diagnostics.CodeAnalysis;
using MiniLcm.Models;
using SIL.LCModel.Core.WritingSystems;
using SIL.WritingSystems;

namespace FwDataMiniLcmBridge.Api.UpdateProxy;

public record UpdateWritingSystemProxy : WritingSystem
{
    private readonly CoreWritingSystemDefinition _lcmWritingSystem;

    [SetsRequiredMembers]
    public UpdateWritingSystemProxy(CoreWritingSystemDefinition lcmWritingSystem)
    {
        _lcmWritingSystem = lcmWritingSystem;
        base.Abbreviation = Abbreviation = _lcmWritingSystem.Abbreviation ?? "";
        base.Name = Name = _lcmWritingSystem.LanguageName ?? "";
        base.Font = Font = _lcmWritingSystem.DefaultFontName ?? "";
    }

    public override required WritingSystemId WsId
    {
        get => _lcmWritingSystem.Id;
        set => throw new NotSupportedException("Changing the ID of a writing system is not supported");
    }

    public override required string Name
    {
        get => _lcmWritingSystem.LanguageName;
        set
        {
            // Otherwise silently do nothing; name should be derived from WsId, so if the name should change then so should the WsId.
            // But FieldWorks can't derive the name of a private-use language, and earlier versions created those without one.
            if (string.IsNullOrEmpty(_lcmWritingSystem.LanguageName) && !string.IsNullOrEmpty(value))
                _lcmWritingSystem.Language = new LanguageSubtag(_lcmWritingSystem.Language, value);
        }
    }

    public override required string Abbreviation
    {
        get => _lcmWritingSystem.Abbreviation;
        set => _lcmWritingSystem.Abbreviation = value;
    }

    public override required string Font
    {
        get => _lcmWritingSystem.DefaultFontName;
        set
        {
            if (value == _lcmWritingSystem.DefaultFontName) return;
            // The file marks the default by its role. Without that, only this machine's own settings know of the new one.
            var fonts = _lcmWritingSystem.Fonts;
            foreach (var old in fonts.Where(font => font == _lcmWritingSystem.DefaultFont || font.Roles.HasFlag(FontRoles.Default)).ToArray())
            {
                old.Roles &= ~FontRoles.Default;
                // Those that SIL suggests for the language say where to get them
                if (old.Roles == 0 && old.Urls.Count == 0) fonts.Remove(old);
            }
            // libpalaso can't read a font without a name
            if (string.IsNullOrEmpty(value))
            {
                _lcmWritingSystem.DefaultFont = null;
                return;
            }
            if (!fonts.TryGet(value, out var font)) font = new FontDefinition(value);
            font.Roles |= FontRoles.Default;
            _lcmWritingSystem.DefaultFont = font;
        }
    }

    // Only FieldWorks users can edit the sorting rules, so an update doesn't write them. CreateWritingSystem does, for one that comes back.
    public override string? IcuCollationRules
    {
        get => null;
        set { }
    }

    public override string? SystemCollationLocale
    {
        get => null;
        set { }
    }
}
