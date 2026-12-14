# Copeland TS JSON design (CTS-JSON-M0a)

**Status:** accepted design, documentation only. Implementation follows the
milestone ladder at the end of this document. No compiler behavior changes in
M0a.

## Executive decision

Copeland handles JSON with one schema and two timings.

- **The schema is the nominal type.** A record, enum, nominal union, array,
  `Map` or `Set` declaration is the complete description of a JSON shape. There
  is no `any`, no `unknown`, no runtime type tree and no cast. Decoding is a
  checked conversion into a nominal value. It either produces a fully valid
  value or a typed error that names the path that failed.
- **Compile time:** data the program owns at build time (configuration,
  fixtures, seed data, assets) is compiled in. Authored data is already handled
  by `.obj.ts` and `.tson` assets. CTS-JSON-M5 adds `.json` files as
  compile-time assets decoded with the same mapping rules as runtime JSON. That
  data is never parsed or stringified at runtime.
- **Runtime:** data that crosses a process boundary while the program runs
  (HTTP bodies, user files, other processes) uses two reserved intrinsics:

```ts
const text: string ! JsonEncodeError = jsonEncode(value);
const orders: Order[] ! JsonDecodeError = jsonDecode<Order[]>(text);
```

Copeland adds no JSON grammar and no JSON parser. At runtime the host parser
does the tokenizing: `JSON.parse` on JavaScript and `Utf8JsonReader` on .NET.
At compile time the compiler host does it. Copeland owns only the typed
mapping, and the frontend emits that as one validated MIR plan per root type.
Both backends generate closed, type-specific code from that plan, the same way
they do for TSON encoding.

## Why this shape

JSON began as JavaScript object literal syntax, and Copeland's object literals
already describe typed records. It would be redundant to give Copeland a second
grammar for data that its own literals can express. Copeland therefore treats
JSON in two ways:

1. **For owned data, JSON is an input format for compile-time values.** This is
   the same idea as `.obj.ts`, and as Oct's `.octagon`. The value goes through
   the binder and ends up as an ordinary compiled constant, so no runtime parse
   or stringify exists.
2. **For foreign data, JSON is a lossy wire format.** It decodes into, and
   encodes from, the same nominal types.

TSON stays the exact, canonical format: it keeps binary64 bit patterns,
separates `int` from `float`, and carries a schema identity. JSON is a sibling
projection of the same nominal declarations, not a conversion from TSON. There
is no runtime TSON-to-JSON operation, and the JSON rules never weaken TSON's.

### Absence and the `null` niche

Copeland has no ambient `null` or `undefined` (see
[Option](copeland-ts-option.md)). JSON's `null` therefore exists only on the
wire. Where the expected type is an `Option`, `null` decodes to `None`.
Everywhere else, `null` is a decode error. `null` never becomes valid Copeland
source syntax, not even inside `.obj.ts`. A JSON file that should become
compiled data goes through the M5 `.json` asset path, which applies the same
`null`-to-`None` rule.

The production JavaScript profile stores `None` as `null` internally (the Option
niche). That is a private detail of the representation. It is safe because:

- the type checker never lets an `Option<T>` be used as a `T`;
- no non-Option type can hold "nothing";
- the niche applies only to payload types whose production representation is
  never `null` (an allow-list in `JavaScriptBackend.IsNicheOptionDefinition`);
- the Node facade (`*.node.js`) accepts absence only as an explicit
  `{ tag: "None" }`.

The JSON decoder is one more boundary of the same kind. JSON `null` reaches a
Copeland value only through the `Option` rule above.

## Source API

### `jsonEncode(value)`

- **Type:** `string ! JsonEncodeError`.
- **Argument:** any expression whose static type is JSON-supported (see the
  mapping below). Unlike `tsonEncode`, arrays, Maps, Sets, Options and
  primitives are allowed at the root, because JSON has no schema-identity
  envelope that would need a nominal root.
- **Evaluation:** the operand is evaluated once each time execution reaches the
  call. Nothing is memoized.
- **Output:** compact JSON text with no whitespace, byte-identical to what
  `JSON.stringify` produces for the equivalent plain JavaScript value. Both
  backends must produce the same bytes. See [Encoding parity](#encoding-parity).
- **`JsonEncodeError`:** an enum with a single case,
  `NonFiniteNumber(path: string)`. JSON cannot represent NaN or ±Infinity, and
  Copeland never writes `null` in their place, which is what `JSON.stringify`
  does silently. When no `float` is reachable in the type, the backends may drop
  the check internally, but the source type is still Result-valued so that
  adding a `float` field later does not change any call site's type.

### `jsonDecode<T>(text)` and `jsonDecodeStrict<T>(text)`

- **Type:** `T ! JsonDecodeError`. The type argument is required. Decoding is
  never inferred from the expected type, because the type argument is the
  schema and it should be visible at the call.
- **`jsonDecodeStrict`:** additionally rejects object keys that the target type
  does not declare. The default `jsonDecode` ignores them, because APIs add
  fields over time.
- **`JsonDecodeError`** is a record:

```ts
enum JsonDecodeErrorKind {
    Syntax,          // the host parser rejected the text
    WrongType,       // e.g. a string where an int is expected
    MissingField,    // a non-Option record field is absent
    NullNotAllowed,  // null where the type is not an Option
    OutOfRange,      // a non-integral or out-of-int32 number for an int
    UnknownCase,     // an enum string or "kind" names no case
    UnknownField,    // strict mode only
    InvalidUnicode,  // a lone surrogate escape inside a string
    LimitExceeded,   // depth, size or element limits
}

record JsonDecodeError {
    kind: JsonDecodeErrorKind;
    path: string;     // "$.orders[3].items[0].cents"
    expected: string; // the Copeland type at that path, e.g. "int"
}
```

The path uses `$` for the root, `.name` for identifier-shaped keys, `[i]` for
array indexes, and `["key"]` (JSON string syntax) for any other key. For
`Syntax` errors the path is always `$`. The two host parsers report syntax
positions differently, and v1 does not normalize them. That is a deliberate
parity choice, not an oversight.

### Intrinsic rules

These follow the rules for `tsonEncode`:

- The three names are reserved. They cannot be declared, shadowed or used as
  first-class values.
- Each takes exactly one argument.
- An unsupported type anywhere reachable from the root is a compile-time error
  that names the path to the offending field.

## Type mapping

| Copeland type | JSON | Decode rule | Encode rule |
| --- | --- | --- | --- |
| `boolean` | `true` / `false` | exact | exact |
| `string` | string | lone-surrogate escapes rejected (`InvalidUnicode`) | escaped exactly as `JSON.stringify` does |
| `int` | number | the binary64 value must be integral and within int32; `-0` decodes to `0` | decimal digits |
| `float`, `number` | number | any finite number | ECMAScript `Number::toString`; non-finite is `NonFiniteNumber` |
| `T[]` | array | every element decoded as `T` | elements in order |
| `Set<T>` | array | duplicates collapse, keeping the first occurrence | insertion order |
| `Map<string, V>` | object | see [Map key order](#map-key-order) | insertion order |
| `Map<int, V>` | object, keys in canonical int form (`"12"`, `"-3"`) | non-canonical keys (`"012"`, `"1.0"`) are `WrongType` | key written in canonical form |
| record | object | fields matched by name; unknown keys ignored (or `UnknownField` in strict mode); duplicate keys take the last value | fields in declaration order |
| `Option<T>` record field (incl. `field?: T`) | key present or absent | an absent key or `null` is `None` | `None` leaves the key out |
| `Option<T>` elsewhere (array element, Map value, root) | `null` or the value | `null` is `None` | `None` is `null` |
| enum whose cases all have no payload | string, the case name exactly as declared | an unknown name is `UnknownCase` | the case name |
| enum with any payload case, nominal union | object `{ "kind": "Case", ...payload }` | dispatch on `kind`, then decode the payload as a record | `kind` first, then payload fields in declaration order |
| `Result`, callables, `Mutable*`, async, iterable, tables, `long`, classes, external or host types | none | compile-time error | compile-time error |

Details:

- **Union payloads are flattened.** In a nominal union such as
  `type Shape = Circle | Rectangle`, the case name is the member record's name,
  and that record's fields sit next to `kind`. In a payload enum such as
  `Node(left: Tree, right: Tree)`, the payload field names become keys.
- **`kind` is reserved inside tagged objects.** A payload field or union member
  field named `kind` is a compile-time error. A per-type override of the tag key
  is deferred until a real API needs it.
- **Enums have exactly one shape.** If any case has a payload, every case uses
  the object form, so nullary cases become `{ "kind": "Dot" }`. An enum is never
  partly strings and partly objects.
- **Nested Options are rejected at compile time.** JSON cannot tell
  `Some(None)` apart from `None`, so `Option<Option<T>>` is not supported.
- **Field names are used exactly as declared.** There is no rename attribute in
  v1.
- **`long` is deferred.** JSON numbers lose precision past 2^53. The portable
  form (a decimal string, or a number checked for exactness) is a later
  decision.
- **Record tables are deferred.** The likely mapping is a table to an array of
  row objects, through the existing TSON table plan's column order.

### Map key order

`JSON.parse` returns objects in ECMAScript property order: keys that are array
indexes (canonical integers from 0 to 2^32 - 2) come first in ascending numeric
order, and then all other keys in the order they appear in the text. A
duplicate key keeps the position of its first occurrence and takes the value of
its last. The JavaScript decoder iterates in that order. The .NET decoder reads
the text in order, so it must reproduce the same ordering explicitly, including
the duplicate-key rule. The `Map` that results has the same insertion order on
both backends. Record fields are not affected, because they are looked up by
name.

## Encoding parity

The encoded bytes are an observable result. Programs hash them, compare them
and send them over the wire. Both backends must produce exactly the text that
`JSON.stringify` produces for the equivalent plain value:

- **Structure:** no whitespace. Keys follow the rules above. In a tagged object,
  `kind` comes first.
- **Strings:** escape `"` as `\"` and `\` as `\\`. Use `\b`, `\f`, `\n`, `\r`
  and `\t`. Write any other code unit below `U+0020` as `\u00xx` (lowercase
  hex). Write a lone surrogate as `\udxxx` (lowercase hex). Everything else,
  including `U+2028`, `U+2029` and non-ASCII text, is written raw.
- **Numbers:** `int` is written as plain decimal. `float` follows ECMAScript
  `Number::toString`: the shortest digits that round-trip, written in plain
  form when the decimal exponent is from -6 through 20, otherwise as `1e+21`
  or `1.5e-7`. `-0` is written as `0`.

On JavaScript this falls out of the host. On .NET it is generated code:
`System.Text.Json`'s writer escapes differently by default, and .NET's
round-trip number formatting uses different exponent rules. The .NET runtime
therefore contains:

- a string escaper that follows the list above;
- a port of `Number::toString` that takes its shortest round-trip digits from
  `double.ToString("R")` and reformats them by the ECMAScript rules.

Decoding parity: both backends read each number as binary64 before checking it
against `int`, so they agree on rounding, range checks and integral checks. A
JSON document gives the same `Ok` value (compared by re-encoding it) or the same
error `kind` and `path` on both backends. `Syntax` errors are the exception:
they agree on `kind` and `path`, which is always `$`.

## Limits

Decoding treats input as hostile. The limits are fixed in v1 and shared by both
backends:

- nesting depth: 64;
- input length: 64 Mi UTF-16 code units;
- elements in one array, object or Map: 1,048,576.

When a limit is exceeded, decoding returns `LimitExceeded` with the path where
it happened. Before anything is allocated, the JavaScript decoder checks the
input length. The .NET decoder sets `JsonReaderOptions.MaxDepth` to 64 and maps
the reader's exception to the error. Recursion in the generated code is bounded
by the same depth counter, so recursive types (`Tree`, `Option<Node>` chains)
cannot overflow the stack.

## Compiler architecture

### Frontend and MIR

The binder recognizes the three intrinsics, checks the type argument or operand
type, and builds one `MirJsonPlan` per root type. The plan sits beside
`MirTsonEncodingPlan` and follows the same model:

- the root type;
- the reachable definitions in a canonical order. For each record: fields in
  declaration order with their JSON keys. For each enum: its shape (string or
  tagged object) and its cases with payload fields;
- the limits.

Two expressions refer to the plan by id:

- `MirJsonEncodeExpression(operand, planId)`;
- `MirJsonDecodeExpression(text, planId, strict)`.

`MirValidator` checks that each plan is closed: every reachable type is
supported, there is no `kind` collision, and there is no nested Option. Backends
receive no frontend state. As with TSON, the plan is the only authority. Neither
backend inspects host objects or reconstructs schema facts.

The generated functions are demand-driven and shared per type within a
compilation unit. Many plans that reach `LineItem` share one `LineItem` reader
and one writer.

### JavaScript backend

- **Decode:** `JSON.parse(text)`, then a generated converter per type. Each
  converter checks the shape and calls the production constructor directly: the
  record class, the enum carrier, or the niche for an Option. On the success
  path no path strings are built. A converter that fails throws a private error
  that collects path segments as it unwinds. The top-level call catches it and
  returns `Err`. A `SyntaxError` from `JSON.parse` maps to `Syntax`. Strings are
  checked with `String.prototype.isWellFormed`.
- **Encode:** a generated writer per type that concatenates precomputed key
  fragments (`'{"id":'`) with values. It escapes strings with `JSON.stringify`,
  because that is exactly the escaping required and V8's fast path does it. It
  writes numbers with `String(n)` after a finiteness check for `float`.
  Production records are class instances with private field names, so plain
  `JSON.stringify(record)` cannot be used directly anyway. Whether fragment
  concatenation or building a plain object tree for one `JSON.stringify` call is
  faster for large outputs is measured in CTS-JSON-M4 and decided by the
  numbers.
- **Diagnostic profile:** the same functions, plus the profile's usual validation
  of carriers.

### .NET backend

- **Decode:** the text is transcoded to UTF-8 into a pooled buffer, then
  generated per-type readers run over `Utf8JsonReader`. There is no DOM,
  `JsonSerializer` or reflection. Unknown keys are skipped with `Skip()`.
  Duplicate keys assign the same local again, so the last value wins. Maps
  collect their entries and are then reordered by the
  [Map key order](#map-key-order) rule.
- **Encode:** a generated writer per type into a string builder, using the
  Copeland string escaper and number formatter above. It does not use
  `Utf8JsonWriter`, whose escaping differs.
- Generated code stays NativeAOT-friendly and trimming-safe: closed, with no
  reflection.

### Compile-time `.json` assets (CTS-JSON-M5)

A `.json` asset is decoded at compile time against its declared type, using the
same `MirJsonPlan` mapping. The compiler host implements the decoder
with `System.Text.Json` and follows the existing asset pipeline: resolution,
SHA-256 evidence, and expansion into ordinary bound record, enum and literal
nodes. The asset leaves no JSON code or text in the output. This completes the
"JSON is just object literals" idea for owned data. Because compile-time and
runtime decoding implement the same mapping twice, each tests the other: the
M5 corpus decodes the same files both ways and compares the results.

## Diagnostics

| Id | Meaning |
| --- | --- |
| COPE-JSON-0001 | A type reachable from the root has no JSON mapping. The message names the path (`Order.items[].handle: Callback`). |
| COPE-JSON-0002 | A tagged object has a payload or union member field named `kind`. |
| COPE-JSON-0003 | `Option<Option<T>>` is reachable. |
| COPE-JSON-0004 | A reserved intrinsic is declared, shadowed, used as a value, or called with the wrong number of arguments. |
| COPE-JSON-0005 | `jsonDecode` is called without a type argument. |

## Example: the json-orders workload

```ts
record LineItem { sku: string; quantity: int; cents: int; }
record Order { id: int; customer: string; status: string; items: LineItem[]; tags: string[]; }
record CustomerTotal { customer: string; cents: int; }
record Summary { orders: int; paid: int; report: CustomerTotal[]; }

function Run(size: int, seed: int): int {
    const text: string = jsonEncode(makeOrders(size, seed))!;
    const orders: Order[] = jsonDecode<Order[]>(text)!;
    // ... tally the paid orders by customer, rank them, take the top 8 ...
    const summary: Summary = { orders: orders.length, paid: paid.length, report: report };
    const output: string = jsonEncode(summary)!;
    // ... digest text.length and output exactly as TS7 does ...
}
```

Record declaration order matches the TypeScript literal order, so
`jsonEncode` produces the same bytes as `JSON.stringify`, and the oracle digest
matches with no adapter.

## Out of scope for v1

- `JsonValue`, a recursive enum for dynamic payloads
  (`Null | Bool | Number | Text | List | Object`). It needs no new runtime
  concept, now that recursive enums work on JavaScript. It ships after typed
  decoding is proven.
- A per-type tag key, field renames, and case-name renames.
- `long`, record tables, and UTF-8 byte input and output.
- Streaming or incremental decoding, and pretty-printed output.
- Pasting JSON into `.obj.ts` source. That would require `null` in source.
  CTS-JSON-M5's `.json` assets cover the need instead.

## Milestone ladder

| Milestone | Scope | Exit evidence |
| --- | --- | --- |
| **CTS-JSON-M0a** | This design. | Accepted. |
| **CTS-JSON-M1** | `jsonEncode` on both backends: binder intrinsic, `MirJsonPlan`, validator, JavaScript and .NET writers, the .NET escaper and `Number::toString` port. | A generated corpus of random values, including edge-case floats and strings, is byte-identical to `JSON.stringify` on both backends. All diagnostics have fixtures. |
| **CTS-JSON-M2** | `jsonDecode` and `jsonDecodeStrict` on both backends: errors and paths, limits, Map key order, duplicate keys. | Round trip `decode(encode(v)) == v`. Every error kind has a fixture with its exact path. |
| **CTS-JSON-M3** | A hostile-input and parity corpus shared by both backends: truncated, deeply nested, oversized, wrong-type, duplicate-key, integer-like-key and lone-surrogate inputs. | Same `Ok` value, or same error `kind` and `path`, on JavaScript and .NET for every vector. |
| **CTS-JSON-M4** | The json-orders Copeland port in TypeScriptBench; JavaScript encode strategy chosen by measurement; profiling pass. | The oracle digest matches. Ratios against TS7 are recorded for both lanes. |
| **CTS-JSON-M5** | Compile-time `.json` assets. | Asset tests. Compile-time and runtime decoding agree on the M3 corpus. |
