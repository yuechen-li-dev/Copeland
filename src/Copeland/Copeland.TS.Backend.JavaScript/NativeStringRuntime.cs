namespace Copeland.TS.Backend.JavaScript;

internal static class NativeStringRuntime
{
    internal static void Emit(JavaScriptTextWriter writer)
    {
        const string source = """
function __cope_native_MutableListCreate() {
    return [];
}

function __cope_native_MutableListAppend(list, value) {
    list.push(value);
}

function __cope_native_MutableArrayFilled(length, initializer) {
    if (length < 0) throw new Error("Copeland mutable array length cannot be negative.");
    return new Array(length).fill(initializer);
}

function __cope_native_StringSplit(value, separator) {
    return value.split(separator);
}

function __cope_native_StringIndexOf(value, search) {
    return value.indexOf(search);
}

function __cope_native_StringIndexOfFrom(value, search, start) {
    return value.indexOf(search, start);
}

function __cope_native_StringCodeAt(value, index) {
    // charCodeAt returns NaN when an integer index is out of bounds.
    const code = value.charCodeAt(index);
    if (code !== code) {
        throw new Error("String index is out of bounds.");
    }
    return code;
}

function __cope_native_StringSlice(value, start, end) {
    return value.slice(start, end);
}

function __cope_native_StringJoin(parts, separator) {
    return parts.join(separator);
}

function __cope_native_StringFromCode(code) {
    if (code < 0 || code > 65535) throw new Error("Invalid UTF-16 code unit.");
    return String.fromCharCode(code);
}

// ASCII case mapping: only A-Z and a-z change, so the result is the same on every backend.
function __cope_native_StringAsciiLower(value) {
    if (!/[^\x00-\x7F]/.test(value)) {
        return value.toLowerCase();
    }
    let result = "";
    for (let index = 0; index < value.length; index += 1) {
        const code = value.charCodeAt(index);
        result += code >= 65 && code <= 90 ? String.fromCharCode(code + 32) : value[index];
    }
    return result;
}

function __cope_native_StringAsciiUpper(value) {
    if (!/[^\x00-\x7F]/.test(value)) {
        return value.toUpperCase();
    }
    let result = "";
    for (let index = 0; index < value.length; index += 1) {
        const code = value.charCodeAt(index);
        result += code >= 97 && code <= 122 ? String.fromCharCode(code - 32) : value[index];
    }
    return result;
}

// Every non-overlapping match; each portable pattern compiles once.
const __cope_native_patterns = new Map();
function __cope_native_StringMatches(value, pattern) {
    let expression = __cope_native_patterns.get(pattern);
    if (expression === undefined) {
        expression = new RegExp(pattern, "g");
        __cope_native_patterns.set(pattern, expression);
    }
    return Object.freeze(value.match(expression) ?? []);
}

// Stable order by precomputed keys: equal keys keep their original order. Strings compare by
// UTF-16 code unit, the same ordinal order .NET uses. A count of -1 keeps every item.
function __cope_native_SortByKeys(items, keys, descending, count) {
    const order = new Array(items.length);
    for (let index = 0; index < order.length; index += 1) {
        order[index] = index;
    }
    const direction = descending ? -1 : 1;
    order.sort((left, right) => {
        const leftKey = keys[left];
        const rightKey = keys[right];
        if (leftKey < rightKey) {
            return -direction;
        }
        if (leftKey > rightKey) {
            return direction;
        }
        return left - right;
    });
    let length = order.length;
    if (count >= 0 && count < length) {
        length = count;
    }
    const result = new Array(length);
    for (let index = 0; index < length; index += 1) {
        result[index] = items[order[index]];
    }
    return Object.freeze(result);
}

// Groups in order of each key's first appearance; each group keeps item order.
function __cope_native_GroupByKeys(items, keys) {
    const groups = new Map();
    for (let index = 0; index < items.length; index += 1) {
        let group = groups.get(keys[index]);
        if (group === undefined) {
            group = [];
            groups.set(keys[index], group);
        }
        group.push(items[index]);
    }
    for (const group of groups.values()) {
        Object.freeze(group);
    }
    return groups;
}
""";
        foreach (string line in source.Split('\n'))
        {
            writer.WriteLine(line);
        }
    }
}
