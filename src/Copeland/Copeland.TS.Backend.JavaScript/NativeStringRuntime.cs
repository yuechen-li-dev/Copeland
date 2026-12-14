namespace Copeland.TS.Backend.JavaScript;

internal static class NativeStringRuntime
{
    internal static void Emit(JavaScriptTextWriter writer, bool production)
    {
        // Arrays the runtime returns are immutable Copeland values. The checked profiles freeze them;
        // production does not, so V8's fast paths for join, spread and copying still apply.
        string frozen = production ? "array" : "Object.freeze(array)";
        writer.WriteLine("function __cope_native_frozen(array) {");
        writer.WriteLine($"    return {frozen};");
        writer.WriteLine("}");
        writer.WriteLine();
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
const __cope_native_non_ascii = /[^\x00-\x7F]/;
function __cope_native_StringAsciiLower(value) {
    if (!__cope_native_non_ascii.test(value)) {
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
    if (!__cope_native_non_ascii.test(value)) {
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
    return __cope_native_frozen(value.match(expression) ?? []);
}

// Stable order by precomputed keys: equal keys keep their original order. Strings compare by
// UTF-16 code unit, the same ordinal order .NET uses. A count of -1 keeps every item.
function __cope_native_SortByKeys(items, keys, descending, count) {
    const packed = __cope_native_PackIntegerKeys(keys, descending);
    if (packed !== null) {
        return __cope_native_TakeByPackedOrder(items, packed, count);
    }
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
    return __cope_native_frozen(result);
}

// Integer keys sort fastest as numbers: each slot holds (rank of key) * length + index, so a
// plain numeric sort orders by key and, for equal keys, by original position. Returns null when
// a key is not an integer or the packed value would leave the exact double range.
function __cope_native_PackIntegerKeys(keys, descending) {
    const length = keys.length;
    if (length === 0) {
        return null;
    }
    let low = keys[0];
    let high = keys[0];
    for (let index = 0; index < length; index += 1) {
        const key = keys[index];
        if (!Number.isInteger(key)) {
            return null;
        }
        if (key < low) {
            low = key;
        }
        if (key > high) {
            high = key;
        }
    }
    if ((high - low + 1) * length > Number.MAX_SAFE_INTEGER) {
        return null;
    }
    const packed = new Float64Array(length);
    for (let index = 0; index < length; index += 1) {
        const rank = descending ? high - keys[index] : keys[index] - low;
        packed[index] = rank * length + index;
    }
    packed.sort();
    return packed;
}

function __cope_native_TakeByPackedOrder(items, packed, count) {
    const length = items.length;
    let taken = length;
    if (count >= 0 && count < taken) {
        taken = count;
    }
    const result = new Array(taken);
    for (let index = 0; index < taken; index += 1) {
        result[index] = items[packed[index] % length];
    }
    return __cope_native_frozen(result);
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
        __cope_native_frozen(group);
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
