namespace Copeland.TS.Backend.CSharp;

internal static class NativeStringRuntime
{
    internal static void Emit(CSharpTextWriter writer)
    {
        const string source = """
internal static global::System.Collections.Generic.List<T> __cope_native_MutableListCreate<T>()
{
    return new global::System.Collections.Generic.List<T>();
}

internal static void __cope_native_MutableListAppend<T>(global::System.Collections.Generic.List<T> list, T value)
{
    list.Add(value);
}

internal static T[] __cope_native_MutableArrayFilled<T>(int length, T initializer)
{
    if (length < 0) throw new global::System.ArgumentOutOfRangeException(nameof(length), "Copeland mutable array length cannot be negative.");
    var result = new T[length];
    global::System.Array.Fill(result, initializer);
    return result;
}

internal static string[] __cope_native_StringSplit(string value, string separator)
{
    if (separator.Length == 0)
    {
        var result = new string[value.Length];
        for (int index = 0; index < value.Length; index++)
        {
            result[index] = value[index].ToString();
        }
        return result;
    }
    return value.Split(separator, global::System.StringSplitOptions.None);
}

internal static int __cope_native_StringIndexOf(string value, string search)
{
    return value.IndexOf(search, global::System.StringComparison.Ordinal);
}

internal static int __cope_native_StringIndexOfFrom(string value, string search, int start)
{
    start = global::System.Math.Clamp(start, 0, value.Length);
    return value.IndexOf(search, start, global::System.StringComparison.Ordinal);
}

internal static int __cope_native_StringCodeAt(string value, int index)
{
    if (unchecked((uint)index) >= (uint)value.Length)
    {
        throw new global::System.InvalidOperationException("String index is out of bounds.");
    }
    return value[index];
}

internal static string __cope_native_StringSlice(string value, int start, int end)
{
    int length = value.Length;
    start = start < 0 ? global::System.Math.Max(length + start, 0) : global::System.Math.Min(start, length);
    end = end < 0 ? global::System.Math.Max(length + end, 0) : global::System.Math.Min(end, length);
    return value.Substring(start, global::System.Math.Max(end - start, 0));
}

internal static string __cope_native_StringJoin(string[] parts, string separator)
{
    return string.Join(separator, parts);
}

internal static string __cope_native_StringFromCode(int code)
{
    if (code < 0 || code > 65535)
    {
        throw new global::System.InvalidOperationException("Invalid UTF-16 code unit.");
    }
    return ((char)code).ToString();
}

// ASCII case mapping: only A-Z and a-z change, so the result is the same on every backend.
internal static string __cope_native_StringAsciiLower(string value)
{
    return string.Create(value.Length, value, static (destination, source) =>
    {
        for (int index = 0; index < source.Length; index++)
        {
            char current = source[index];
            destination[index] = current >= 'A' && current <= 'Z' ? (char)(current + 32) : current;
        }
    });
}

internal static string __cope_native_StringAsciiUpper(string value)
{
    return string.Create(value.Length, value, static (destination, source) =>
    {
        for (int index = 0; index < source.Length; index++)
        {
            char current = source[index];
            destination[index] = current >= 'a' && current <= 'z' ? (char)(current - 32) : current;
        }
    });
}

// Every non-overlapping match. ECMAScript mode reads the portable pattern subset like JavaScript.
private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<string, global::System.Text.RegularExpressions.Regex> __cope_native_patterns = new();

internal static string[] __cope_native_StringMatches(string value, string pattern)
{
    var expression = __cope_native_patterns.GetOrAdd(pattern, static text => new global::System.Text.RegularExpressions.Regex(
        text, global::System.Text.RegularExpressions.RegexOptions.ECMAScript));
    var matches = expression.Matches(value);
    var result = new string[matches.Count];
    for (int index = 0; index < result.Length; index++)
    {
        result[index] = matches[index].Value;
    }
    return result;
}

// Stable order by precomputed keys: equal keys keep their original order. Strings compare
// ordinally, the UTF-16 code unit order JavaScript uses. A count of -1 keeps every item.
internal static T[] __cope_native_SortByKeys<T, K>(T[] items, K[] keys, bool descending, int count)
{
    var order = new int[items.Length];
    for (int index = 0; index < order.Length; index++)
    {
        order[index] = index;
    }
    int direction = descending ? -1 : 1;
    global::System.Array.Sort(order, (left, right) =>
    {
        int compared = __cope_native_CompareKeys(keys[left], keys[right]);
        if (compared != 0)
        {
            return compared * direction;
        }
        return left.CompareTo(right);
    });
    int length = order.Length;
    if (count >= 0 && count < length)
    {
        length = count;
    }
    var result = new T[length];
    for (int index = 0; index < length; index++)
    {
        result[index] = items[order[index]];
    }
    return result;
}

internal static int __cope_native_CompareKeys<K>(K left, K right)
{
    if (left is string leftText && right is string rightText)
    {
        return global::System.Math.Sign(string.CompareOrdinal(leftText, rightText));
    }
    return global::System.Math.Sign(global::System.Collections.Generic.Comparer<K>.Default.Compare(left, right));
}

// Groups in order of each key's first appearance; each group keeps item order.
internal static global::System.Collections.Generic.Dictionary<K, T[]> __cope_native_GroupByKeys<T, K>(T[] items, K[] keys)
    where K : notnull
{
    var groups = new global::System.Collections.Generic.Dictionary<K, global::System.Collections.Generic.List<T>>();
    for (int index = 0; index < items.Length; index++)
    {
        if (!groups.TryGetValue(keys[index], out var group))
        {
            group = new global::System.Collections.Generic.List<T>();
            groups.Add(keys[index], group);
        }
        group.Add(items[index]);
    }
    var result = new global::System.Collections.Generic.Dictionary<K, T[]>();
    foreach (var pair in groups)
    {
        result.Add(pair.Key, pair.Value.ToArray());
    }
    return result;
}
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}
