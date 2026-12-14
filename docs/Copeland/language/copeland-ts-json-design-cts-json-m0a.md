# Copeland TS JSON design (CTS-JSON-M0a)

**Status:** accepted and implemented. CTS-JSON-M1 through M6 implement it; see
[Implementation record](#implementation-record) for the places where
measurement or the codebase changed a decision.

## Executive decision

Copeland handles JSON with one schema and two timings.

- **The schema is the nominal type.** A record, enum, nominal union, array,
  `Map` or `Set` declaration is the complete description of a JSON shape. There
  is no `any`, no `unknown`, no runtime type tree and no cast. Decoding is a
  checked conversion into a nominal value. It either produces a fully valid
  value or a typed error that names the path that failed.
- **Compile time:** data the program owns at build time (configuration,
  fixtures, seed data, assets) is compiled in. Authored data is already handled
  by `.obj.ts` and `.tson` assets. `.json` files are compile-time assets too:
  `const config: Config = jsonAsset("config.json");` decodes the file with the
  same mapping rules as runtime JSON, strictly. That data is never parsed or
  stringified at runtime.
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

- The four intrinsic names (`jsonEncode`, `jsonDecode`, `jsonDecodeStrict`,
  `jsonAsset`) and the three compiler-owned type names are reserved. They
  cannot be declared, shadowed or used as first-class values.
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
| `Map<string, V>` | object | see [Map key order](#map-key-order) | ECMAScript property order, see [Map key order](#map-key-order) |
| `Map<int, V>` | object, keys in canonical int form (`"12"`, `"-3"`) | non-canonical keys (`"012"`, `"1.0"`) are `WrongType` | key written in canonical form |
| record | object | fields matched by name; unknown keys ignored (or `UnknownField` in strict mode); duplicate keys take the last value | fields in declaration order |
| `Option<T>` record field (incl. `field?: T`) | key present or absent | an absent key or `null` is `None` | `None` leaves the key out |
| `Option<T>` elsewhere (array element, Map value, root) | `null` or the value | `null` is `None` | `None` is `null` |
| enum whose cases all have no payload | string, the case name exactly as declared | an unknown name is `UnknownCase` | the case name |
| enum with any payload case, nominal union | object `{ "kind": "Case", ...payload }` | dispatch on `kind`, then decode the payload fields | `kind` first, then payload fields in declaration order |
| `Result`, callables, `Mutable*`, async, iterable, tables, `long`, classes, external or host types | none | compile-time error | compile-time error |

Details:

- **Union payloads are flattened.** In a nominal union such as
  `type Shape = Circle | Rectangle`, the case name is the member record's name,
  and that record's fields sit next to `kind`. In a payload enum such as
  `Node(left: Tree, right: Tree)`, the payload field names become keys. The
  rule is structural: any case written `Name(value: Name)`, which is exactly
  what a union declares, flattens. A union and its equivalent payload enum
  therefore encode identically, as the union design requires.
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

JavaScript objects use ECMAScript property order: keys that are array indexes
(canonical integers from 0 to 2^32 - 2) come first in ascending numeric order,
and then all other keys in insertion order. Both directions follow it.

- **Decode.** `JSON.parse` returns objects in this order, with array-index keys
  first and the rest in text order. A duplicate key keeps the position of its
  first occurrence and takes the value of its last. The JavaScript decoder
  iterates in that order. The .NET decoder reads the text in order, so it
  reproduces the same ordering explicitly, including the duplicate-key rule.
- **Encode.** A `Map` is written as `JSON.stringify(Object.fromEntries(map))`
  would write it: array-index keys first, then the rest in insertion order.
  `Map<int, V>` keys are compared in their decimal form, so non-negative keys
  come first. Encoding a decoded `Map` therefore reproduces the same order.

The `Map` that results has the same insertion order on both backends. Record
fields are not affected, because they are looked up by name.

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

On JavaScript this falls out of the host, because the encoder calls
`JSON.stringify`. On .NET it is generated code: `System.Text.Json`'s writer
escapes differently by default, and .NET's round-trip number formatting uses
different exponent rules. The .NET runtime therefore contains:

- a string escaper that follows the list above;
- a port of `Number::toString` that takes its shortest round-trip digits from
  `double.ToString("R")` and reformats them by the ECMAScript rules.

Decoding parity: both backends read each number as binary64 before checking it
against `int`, so they agree on rounding, range checks and integral checks. A
JSON document gives the same `Ok` value (compared by re-encoding it) or the same
error `kind` and `path` on both backends. `Syntax` errors are the exception:
they agree on `kind` and `path`, which is always `$`.

Two rules about the input text itself keep the backends aligned:

- **Well-formed input.** Text that contains a lone surrogate code unit is
  `InvalidUnicode` at `$`, checked before parsing. `JSON.parse` accepts such
  text and .NET cannot transcode it to UTF-8, so the check comes first on both
  backends and in `jsonAsset`. Escaped lone surrogates (`"\ud800"`) are a
  different case: the text is well-formed, and the decoded string is rejected at
  its own path, as the type mapping says.
- **Syntax first.** When the text is not valid JSON, the result is `Syntax`
  even if a type error comes earlier in the text. `JSON.parse` sees the whole
  document before any converter runs. The streaming .NET decoder can find a type
  error first, so it checks the rest of the text and reports `Syntax` instead
  when the text is invalid. A leading byte-order mark is `Syntax`, as it is for
  `JSON.parse`.

## Limits

Decoding treats input as hostile. The limits are fixed in v1 and shared by both
backends:

- nesting depth of the decoded value: 64;
- input length: 64 Mi UTF-16 code units;
- elements in one array, object or Map: 1,048,576.

When a limit is exceeded, decoding returns `LimitExceeded` with the path where
it happened. Before parsing, both decoders check the input length. The depth
limit applies to the value being decoded. Recursion in the generated code is
bounded by the same depth counter, so recursive types (`Tree`, `Option<Node>`
chains) cannot overflow the stack. Nesting inside ignored fields is not
limited: V8's `JSON.parse` has no depth limit, so the .NET parser runs with
`MaxDepth = int.MaxValue` and both backends skip such fields the same way.

## Compiler architecture

### Frontend and MIR

The binder recognizes the intrinsics, checks the operand or type argument
against the mapping (reporting the path to the first unsupported part), and
lowers each call to a typed native operation: `JsonEncode`, `JsonDecode` or
`JsonDecodeStrict`. The root type is carried by the call's own types: the
argument type for encode, and the Result success type for decode. Native
operations already flow through every MIR traversal, so JSON needs no new
expression kind.

Shape rules live in one place, `MirJson`, which both backends and
`MirValidator` use:

- which enums are string-shaped;
- which cases flatten;
- which types are reachable from a root, in a deterministic order;
- the limits.

`MirValidator` checks that every reachable type of a JSON call is supported and
that the compiler-owned error types are declared. The generated functions are
demand-driven: one per reachable type, shared by all roots in a program.

The compiler-owned types (`JsonEncodeError`, `JsonDecodeErrorKind`,
`JsonDecodeError`) are shared singletons, like `Length`. `JsonDecodeError` uses
a reserved record identity above every module's numbered range, so a project
that uses JSON in several modules has exactly one of each. They are declared
only in sources that mention a JSON intrinsic or type name, so programs that do
not use JSON compile to the same MIR as before.

### JavaScript backend

- **Encode:** a generated function per type builds a plain JavaScript mirror
  of the value. Records become object literals in declaration order, a `None`
  field becomes `undefined`, which `JSON.stringify` omits, union cases become
  `{ kind, ...fields }`, and Maps become null-prototype objects. Arrays of
  strings, ints and booleans are used as they are. Floats get a finiteness
  check that reports the failing path. The root calls `JSON.stringify` once,
  so the bytes are `JSON.stringify`'s by construction. CTS-JSON-M4 measured
  this against building the text in JavaScript: on json-orders' 16,384 orders,
  encoding took 57 ms with string building and 9.6 ms with the mirror, against
  7.5 ms for `JSON.stringify` of an equivalent plain value.
- **Decode:** `JSON.parse(text)`, then a generated converter per type. Each
  converter checks the shape and calls the production constructor directly:
  the record literal, the enum carrier, or the niche for an Option. In the
  production profile a parsed object whose own keys are exactly the record's
  fields, in declaration order, already is that record: the converter checks and
  converts its fields in place and returns the same object. Parsed arrays are
  likewise converted in place and then frozen. On the success path no path
  strings are built. A converter that fails throws a
  private error that collects path segments as it unwinds. Each record or
  array function has one `try`, and an integer marks the field being read. A
  `SyntaxError` from `JSON.parse` maps to `Syntax`. Strings and object keys are
  checked with `String.prototype.isWellFormed`. Keys inherited from
  `Object.prototype` (`constructor`, `toString`, `__proto__` and others) are
  read as own properties only.
- **Diagnostic profile:** the same functions, plus the profile's usual
  validation of carriers.

### .NET backend

- **Decode:** a streaming decoder over `Utf8JsonReader`, with no document tree,
  no reflection and no `JsonSerializer`. The text is transcoded once into a
  pooled UTF-8 buffer. Each generated record reader reads the object's members
  in text order into per-field locals, matching names against precomputed UTF-8
  bytes. For a duplicate key the later value replaces the earlier one, and an
  unknown key is skipped (or rejected in strict mode). After the object closes,
  the reader reports any failure in declaration order, which is the order the
  JavaScript converter reads fields from the parsed object. A failure inside a
  field's value is remembered rather than returned, because a later duplicate
  key may replace that value, as it would in `JSON.parse`'s result. Maps collect
  their entries and then apply ECMAScript property order. A tagged enum scans
  the object for `kind` first, then reads it again with that case's reader.
  Version 1 decoded through `JsonDocument`; CTS-JSON-M6 measured the streaming
  decoder at about half its time on json-orders.
- **Encode:** a generated writer per type into a `StringBuilder`, using the
  Copeland string escaper and number formatter above. It does not use
  `Utf8JsonWriter`, whose escaping differs.
- Generated code stays NativeAOT-friendly and trimming-safe: closed, with no
  reflection.

### Compile-time `.json` assets

`jsonAsset("file.json")` is allowed only as the initializer of an explicitly
typed local `const`, the same position as `tsonAsset`. It resolves the file
through the existing asset resolver and parses it with `System.Text.Json` in
the compiler. It decodes the file against the declared type with
`jsonDecodeStrict`'s rules, using a second, independent implementation of the
mapping, and expands the value into ordinary bound record, enum, array and
literal nodes. Decoding is strict because owned data should not carry keys its
type does not declare: a mistyped key is a compile error. Maps and Sets are not
supported in assets yet, because there is no bound literal form for them. A
test decodes the same file at compile time and at runtime and requires
identical results on both backends.

## Diagnostics

| Id | Meaning |
| --- | --- |
| COPE-JSON-0001 | A type reachable from the root has no JSON mapping. The message names the path (`Order.items[].handle: Callback`). |
| COPE-JSON-0002 | A tagged object has a payload or union member field named `kind`. |
| COPE-JSON-0003 | `Option<Option<T>>` is reachable. |
| COPE-JSON-0004 | A reserved intrinsic is declared, shadowed, used as a value, or called with the wrong number of arguments. |
| COPE-JSON-0005 | `jsonDecode` is called without a type argument. |
| COPE-JSON-ASSET-0001 | `jsonAsset` is used outside a typed local `const`, takes the wrong arguments, or targets a Map or Set. |
| COPE-JSON-ASSET-0002 | The asset path is not a resolvable `.json` file (or `tsonAsset` was given a `.json` file). |
| COPE-JSON-ASSET-0003 | The asset is not valid JSON, or does not decode strictly: the message gives the kind, path and expected type. |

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
- Incremental (chunked) decoding, and pretty-printed output.
- Pasting JSON into `.obj.ts` source. That would require `null` in source.
  `.json` assets cover the need instead.
- Maps and Sets in compile-time assets.

## Milestone ladder

| Milestone | Scope | Exit evidence |
| --- | --- | --- |
| **CTS-JSON-M0a** | This design. | Accepted. |
| **CTS-JSON-M1** | `jsonEncode` on both backends: binder intrinsic, `MirJsonPlan`, validator, JavaScript and .NET writers, the .NET escaper and `Number::toString` port. | A generated corpus of random values, including edge-case floats and strings, is byte-identical to `JSON.stringify` on both backends. All diagnostics have fixtures. |
| **CTS-JSON-M2** | `jsonDecode` and `jsonDecodeStrict` on both backends: errors and paths, limits, Map key order, duplicate keys. | Round trip `decode(encode(v)) == v`. Every error kind has a fixture with its exact path. |
| **CTS-JSON-M3** | A hostile-input and parity corpus shared by both backends: truncated, deeply nested, oversized, wrong-type, duplicate-key, integer-like-key and lone-surrogate inputs. | Same `Ok` value, or same error `kind` and `path`, on JavaScript and .NET for every vector. |
| **CTS-JSON-M4** | The json-orders Copeland port in TypeScriptBench; JavaScript encode strategy chosen by measurement; profiling pass. | The oracle digest matches. Ratios against TS7 are recorded for both lanes. |
| **CTS-JSON-M5** | Compile-time `.json` assets. | Asset tests. Compile-time and runtime decoding agree on the M3 corpus. |
| **CTS-JSON-M6** | Performance: JSON-shaped production records on JavaScript, Options without wrappers on .NET, the streaming .NET decoder. | The M3 corpus still agrees on both backends. Before and after numbers are recorded below. |

## Implementation record

The decisions above stand, with four refinements made while implementing:

1. **No new MIR expression kinds.** The calls are typed native operations, and
   the shape rules live in `MirJson`. Every MIR traversal already handles
   native calls, so this avoided extending more than fifteen traversal
   switches, several of which have silent defaults.
2. **Map encoding follows ECMAScript property order** instead of insertion
   order. It is the order `JSON.stringify` gives the equivalent object and the
   order decoding produces, so a round trip is stable. It also lets the
   JavaScript encoder hand Maps to `JSON.stringify`.
3. **The JavaScript encoder builds a plain mirror and calls `JSON.stringify`.**
   M4 measured it at about six times faster than building text in JavaScript
   (see above).
4. **.NET first decoded through `JsonDocument`**, so both backends walked the
   same tree. CTS-JSON-M6 replaced it with a streaming decoder that keeps the
   same decisions; see [the .NET backend](#net-backend) and
   [the input rules](#encoding-parity).

### json-orders results (CTS-JSON-M4)

The TypeScriptBench `json-orders` Copeland port matches the oracle digest on
both backends, so its encoded text is byte-identical to `JSON.stringify`.
These are local late-batch medians on a noisy two-core machine, as TS7 time
divided by lane time:

| Lane | Median | Ratio |
| --- | --- | --- |
| TypeScript 7 → Node | 29.3 ms | 1.00× |
| Copeland → JS → Node | 49.8 ms | 0.59× |
| Copeland → C# → .NET | 51.4 ms | 0.57× |

The JavaScript lane builds its orders twice as fast as TS7 (7.7 ms against
15.4 ms). It encodes within 2 ms of native `JSON.stringify`, and decodes about
4 ms slower than `JSON.parse` alone. The remaining gap is garbage collection:
41% of the profile. TS7's objects are already `JSON.stringify` input and
`JSON.parse` output. Copeland's production records are class instances with
private `$fN` slots, so encoding builds one extra object graph and decoding
builds another. The next lever is a production record representation whose
instances are JSON-shaped, which would make both copies unnecessary. That is a
compiler-wide representation decision; M6 made it (below).

### Performance pass (CTS-JSON-M6)

The M4 profile pointed at representation rather than JSON code, so M6 changed
three things:

1. **JavaScript production records are plain objects.** The production
   factory returns an object literal with the declared field names, in
   declaration order, with no carrier class and no brand. V8 gives such a
   literal the same hidden class as a `JSON.parse` object with the same keys, so
   `jsonEncode` passes records of strings, ints and booleans straight to
   `JSON.stringify`, and `jsonDecode` keeps the parsed objects (see
   [the JavaScript backend](#javascript-backend)). Production validation at the
   JavaScript boundary is structural: an object (not an array) with exactly the
   declared own keys and correctly typed fields. The diagnostic profile still
   validates branded carriers. A field named `__proto__` keeps a private slot,
   because an object literal cannot declare it as an own key.
2. **.NET Options carry no wrapper.** When the payload can never be null in C#,
   `Option<T>` is `T?`: `Nullable<T>` for value types (no allocation) and a
   nullable reference whose `null` is `None` otherwise. This is the same
   allow-list rule as the JavaScript `null` niche. Nested Options, and payloads
   whose C# form could be null, keep the case-record form. Construction,
   matching, payload reads, JSON, TSON and the NuGet DTO projection all go
   through one set of helpers.
3. **.NET decodes by streaming** with `Utf8JsonReader`, as described above.

TypeScriptBench late-batch medians on the same noisy two-core machine, as TS7
time divided by lane time:

| Workload | Lane | M4 | M6 |
| --- | --- | --- | --- |
| json-orders | Copeland → JS → Node | 0.59× | 0.85× |
| json-orders | Copeland → C# → .NET | 0.57× | 0.65× |
| binary-trees | Copeland → JS → Node | — | 1.06× |
| binary-trees | Copeland → C# → .NET | 0.26× | 1.29× |

An A/B run of the JavaScript lane over eleven workloads showed no regressions
from plain records. binary-trees, json-orders and csr-matvec got
13–29% faster. On .NET, binary-trees went from 200.7 ms to 35.5 ms once its
`Option<Node>` children stopped allocating wrappers. On json-orders the .NET
decode phase went from 28.1 ms to 15.4 ms. On JavaScript, garbage
collection is still a large share of the json-orders profile; it was not
profiled further in M6.
