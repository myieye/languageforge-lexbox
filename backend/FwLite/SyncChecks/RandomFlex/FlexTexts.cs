using MiniLcm.Models;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SyncChecks.Twins;

namespace SyncChecks.RandomFlex;

/// <summary>The texts of <see cref="TwinTexts"/> as LibLCM holds them, made without our bridge.</summary>
public static class FlexTexts
{
    public static ITsString Make(string name, string ws, Func<string, int> handle)
    {
        var builder = TsStringUtils.MakeIncStrBldr();
        foreach (var span in TwinTexts.RichText(name, ws).Spans)
        {
            var props = TsStringUtils.MakePropsBldr();
            props.SetIntPropValues((int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, handle(ws == span.Ws.Code ? ws : "en"));
            SetToggle(FwTextPropType.ktptBold, span.Bold);
            SetToggle(FwTextPropType.ktptItalic, span.Italic);
            if (span.NamedStyle is not null) props.SetStrPropValue((int)FwTextPropType.ktptNamedStyle, span.NamedStyle);
            if (span.ForeColor is not null) props.SetIntPropValues((int)FwTextPropType.ktptForeColor, (int)FwTextPropVar.ktpvDefault, 0x030201);
            if (span.FontSize is { } size) props.SetIntPropValues((int)FwTextPropType.ktptFontSize, (int)FwTextPropVar.ktpvMilliPoint, size);
            builder.AppendTsString(TsStringUtils.MakeString(span.Text, props.GetTextProps()));

            void SetToggle(FwTextPropType type, RichTextToggle? toggle)
            {
                if (toggle == RichTextToggle.On) props.SetIntPropValues((int)type, (int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
            }
        }
        return builder.GetString();
    }
}
