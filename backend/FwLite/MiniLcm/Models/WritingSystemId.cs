using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiniLcm.Exceptions;
using SIL.WritingSystems;

namespace MiniLcm.Models;

public class WritingSystemIdJsonConverter : JsonConverter<WritingSystemId>
{
    public override WritingSystemId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var wsId = reader.GetString();
        if (wsId is null) return WritingSystemId.Default;
        return WritingSystemId.Parse(wsId, null);
    }

    public override void Write(Utf8JsonWriter writer, WritingSystemId value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }

    public override WritingSystemId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return Read(ref reader, typeToConvert, options);
    }

    public override void WriteAsPropertyName(Utf8JsonWriter writer, WritingSystemId value, JsonSerializerOptions options)
    {
        writer.WritePropertyName(value.ToString());
    }
}

//A TypeConverter is required so reflection-based consumers (SystemTextJsonPatch's
//DictionaryTypedPropertyProxy, ASP.NET Core route/config binding, ...) can convert
//string ↔ WritingSystemId. Without it, callers fall back to less-typed paths.
[JsonConverter(typeof(WritingSystemIdJsonConverter))]
[TypeConverter(typeof(WritingSystemIdTypeConverter))]
public readonly record struct WritingSystemId: ISpanFormattable, ISpanParsable<WritingSystemId>
{
    public string Code { get => field ?? "default"; init; }
    public bool IsAudio { get; } = false;

    public static readonly WritingSystemId Default = "default";

    public static WritingSystemId FromUnknown(object? obj)
    {
        if (obj is WritingSystemId wsId) return wsId;
        if (obj is string str) return new WritingSystemId(str);
        throw new ArgumentException($"Unable to convert object: '{obj}' to writing system id", nameof(obj));
    }

    public WritingSystemId(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (code == "default")
        {
            Code = code;
        }
        else if (code.Length > 0 && IetfLanguageTag.TryGetParts(code,
                     out string? subtag,
                     out string? script,
                     out string? region,
                     out string? variants))
        {
            Code = code;
            IsAudio = script?.Equals(WellKnownSubtags.AudioScript, StringComparison.OrdinalIgnoreCase) == true &&
                      variants?.Split('-').Any(v => v == WellKnownSubtags.AudioPrivateUse) == true;
        }
        else
        {
            throw new InvalidWritingSystemIdException(code);
        }
    }

    /// <summary>
    /// The code with the usual capitals: pt-br is pt-BR (RFC 5646, section 2.1.1).
    /// FieldWorks does the same with <see cref="IetfLanguageTag.Canonicalize"/>, which can't be used here,
    /// because it only works after the SLDR has been initialized. That one also leaves out a script that is implied (en-Latn is en).
    /// </summary>
    public WritingSystemId WithStandardCapitals()
    {
        if (Code == "default") return this;
        var parts = Code.Split('-');
        var privateUse = Array.FindIndex(parts, part => part is "x" or "X");
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (privateUse >= 0 && i > privateUse)
                parts[i] = StandardSubtags.CommonPrivateUseVariants.TryGet(part, out var known) ? known.Code : part;
            else if (i > 0 && part.Length == 2)
                parts[i] = part.ToUpperInvariant();
            else if (i > 0 && part.Length == 4 && char.IsAsciiLetter(part[0]))
                parts[i] = char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant();
            else
                parts[i] = part.ToLowerInvariant();
        }
        return new WritingSystemId(string.Join('-', parts));
    }

    public static implicit operator string(WritingSystemId ws) => ws.Code;
    public static implicit operator WritingSystemId(string code) => new(code);
    public static implicit operator WritingSystemId(ReadOnlySpan<char> code) => new(new string(code));

    public override string ToString()
    {
        return Code;
    }

    public bool Equals(WritingSystemId other)
    {
        return string.Equals(Code, other.Code, StringComparison.OrdinalIgnoreCase);
    }

    public override int GetHashCode()
    {
        return Code.GetHashCode(StringComparison.OrdinalIgnoreCase);
    }

    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return Code;
    }

    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        Code.AsSpan().CopyTo(destination);
        charsWritten = Code.Length;
        return true;
    }

    public static WritingSystemId Parse(string s, IFormatProvider? provider)
    {
        return s;
    }

    public static bool TryParse(string? s, IFormatProvider? provider, out WritingSystemId result)
    {
        result = default;
        if (s is null) return false;
        result = s;
        return true;
    }

    public static WritingSystemId Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return s;
    }

    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out WritingSystemId result)
    {
        result = s;
        return true;
    }
}

public class WritingSystemIdTypeConverter : TypeConverter
{
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType)
        => sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    public override object? ConvertFrom(ITypeDescriptorContext? context, CultureInfo? culture, object value)
        => value is string s ? WritingSystemId.Parse(s, culture) : base.ConvertFrom(context, culture, value);

    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType)
        => destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    public override object? ConvertTo(ITypeDescriptorContext? context, CultureInfo? culture, object? value, Type destinationType)
        => destinationType == typeof(string) && value is WritingSystemId wsId
            ? wsId.Code
            : base.ConvertTo(context, culture, value, destinationType);
}
