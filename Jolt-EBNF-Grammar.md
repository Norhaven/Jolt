### Jolt EBNF Grammar
### Derived from the Jolt language documentation and the parser in Jolt/Parsing.

### Notation used throughout:
###   =          defines a production rule
###   |          alternation (ordered: first match wins)
###   { … }      zero or more repetitions
###   [ … ]      optional (zero or one occurrence)
###   ( … )      grouping
###   " … "      terminal string / keyword
###   (* … *)    comment / annotation


### ══════════════════════════════════════════════════════════════════
### §1  TOP-LEVEL TRANSFORMER STRUCTURE
### ══════════════════════════════════════════════════════════════════

### A Jolt transformer is a JSON object whose keys and string values
### carry Jolt expressions.  Non-expression values (plain JSON objects,
### arrays, numbers, booleans, null) are passed through unchanged.

transformer
    = json-object
    ;

json-object
    = "{" [ property-entry { "," property-entry } ] "}"
    ;

property-entry
    = property-key ":" property-value
    ;

### Keys are JSON strings, but many encode a Jolt key-expression.
property-key
    = '"' key-expression '"'
    ;

### Values are either Jolt expressions (JSON strings), nested objects /
### arrays, raw JSON literals, or — when inside a using-key — a
### statement-block array.
property-value
    = '"' value-expression '"'     (* Jolt expression          *)
    | json-object                  (* nested transformer object *)
    | json-array                   (* template or literal array *)
    | statement-block              (* only valid under using-key *)
    | match-case-list              (* only valid under match-key *)
    | json-scalar                  (* passthrough literal        *)
    ;

json-array
    = "[" [ property-value { "," property-value } ] "]"
    ;

json-scalar
    = "true" | "false" | "null" | json-number
    ;


### ══════════════════════════════════════════════════════════════════
### §2  VALUE EXPRESSIONS
### ══════════════════════════════════════════════════════════════════

### An expression is a binary expression tree whose leaves are postfix
### expressions.  Unary logical-NOT is a prefix on any postfix expression.
### Pipe-chains and index/slice suffixes bind more tightly than any
### operator, including "!", and are attached directly to their source.

value-expression
    = null-coalesce-expr
    ;

null-coalesce-expr
    = logical-or-expr { "??" logical-or-expr }
    ;

logical-or-expr
    = logical-and-expr { "||" logical-and-expr }
    ;

logical-and-expr
    = equality-expr { "&&" equality-expr }
    ;

equality-expr
    = relational-expr { ( "==" | "!=" ) relational-expr }
    ;

relational-expr
    = additive-expr { ( "<=" | ">=" | "<" | ">" ) additive-expr }
    ;

additive-expr
    = multiplicative-expr { ( "+" | "-" ) multiplicative-expr }
    ;

multiplicative-expr
    = unary-expr { ( "*" | "/" | "%" ) unary-expr }
    ;

### Unary logical-NOT prefixes the entire postfix-expr, pipe chain included.
unary-expr
    = [ "!" ] postfix-expr
    ;

### A postfix-expr is a pipe-source optionally followed by a chain of
### piped method calls, or a primary that cannot start a pipe chain.
postfix-expr
    = pipe-source { pipe-suffix }
    | json-path                    (* $.some.path — not pipeable, see §10  *)
    | string-literal               (* 'text'                                *)
    | number-literal
    | boolean-literal
    | "null"
    ;

### The expressions a pipe chain can start from.
pipe-source
    = method-call [ index-suffix ] (* #m(…), #m(…)[…]                      *)
    | var-reference                (* @name, @name.prop, @name?.prop,
                                      @name[…]                              *)
    | array-literal                (* [ … ]   inline array                  *)
    | object-literal               (* { … }   inline object                 *)
    | "(" value-expression ")"
    ;


### ══════════════════════════════════════════════════════════════════
### §3  PIPE SUFFIX AND INDEX SUFFIX
### ══════════════════════════════════════════════════════════════════

### Pipe: threads the preceding result as the first argument of the
### next call.  When used as a pipe target, that first argument is
### omitted from the explicit argument list.  A piped call's result may
### itself be indexed or sliced before the chain continues.
pipe-suffix
    = pipe-operator "#" method-name "(" [ argument-list ] ")" [ index-suffix ]
    ;

pipe-operator
    = "->"     (* pipe: always calls the method, even with a null or
                  missing value                                        *)
    | "?->"    (* null-conditional pipe: when the value is null or
                  missing, skips this call and the rest of the chain,
                  and the chain gives null                             *)
    ;

### Index / slice: postfix bracket notation on a variable (§10), on a
### dereferenced property of one (§10), or on a method-call result,
### including a piped one.
index-suffix
    = "[" index-or-range "]"
    ;

index-or-range
    = range-expression
    ;


### ══════════════════════════════════════════════════════════════════
### §4  METHOD CALLS
### ══════════════════════════════════════════════════════════════════

method-call
    = "#" method-name "(" [ argument-list ] ")"
    ;

method-name
    = identifier { "." identifier }
    ;

### A method in a namespace may be called by its qualified name, its
### namespace and its own name separated by dots (e.g. #acme.shout(…)
### or #acme.orders.total(…)). A name alone calls a standard library
### method first, then an external method outside of any namespace,
### then the one external method in a namespace with that name (JLT606
### when more than one namespace has it).

argument-list
    = argument { "," argument }
    ;

### An argument is one of: a general value expression, a lambda, a
### bare range expression (for slice / substring parameters), or a
### regex literal (for a parameter that takes a pattern, including the
### pattern of #is, where it can also be part of an array or object
### pattern).
argument
    = lambda-expression
    | range-expression             (* only where a range is the sole argument *)
    | regex-literal                (* only for a pattern parameter or in an is-pattern (JLT602) *)
    | value-expression
    ;

### A regex literal is a .NET regular expression between slashes, e.g.
### /^\d{3}$/i, read as it's written: quotes and braces are written
### once and never interpolate.  A "/" starts one only straight after
### a "(", ",", "[" or ":", where it can't be a division.  Anywhere
### other than a pattern parameter or a part of an is-pattern, such as
### an index (@x[/a/]) or a value, it's an error (JLT602).
### A backslash escapes the character after it, so a "/" in the
### pattern is written "\/", and a "/" within a character class (e.g.
### [/]) is part of it, as is a "]" straight after the class's "[" or
### "[^".  The pattern can't be empty, and must be a valid regular
### expression (JLT601).  It ends at its closing "/" (JLT599), followed
### by any flags, each given once (JLT600): i (ignore case), m
### (multiline), s (single line), x (ignore pattern whitespace) and n
### (explicit capture).
regex-literal
    = "/" regex-part { regex-part } "/" { regex-flag }
    ;

regex-part
    = "\" ? any character ?
    | "[" [ "^" ] [ "]" ] { "\" ? any character ? | ? any character except "]" ? } "]"
    | ? any character except "/", "\" and "[" ?
    ;

regex-flag
    = "i" | "m" | "s" | "x" | "n"
    ;


### ══════════════════════════════════════════════════════════════════
### §5  LAMBDA EXPRESSIONS
### ══════════════════════════════════════════════════════════════════

### Lambdas carry one or two bound variables and a body expression.
### One-variable form:   @x : body
### Two-variable form:   @x ; @y : body
### The semicolon-separated pair is used for (accumulator ; current)
### lambdas such as #reduce and #zip, as well as two-parameter
### external Func<> lambdas.

lambda-expression
    = lambda-params ":" value-expression
    ;

lambda-params
    = var-name [ ";" var-name ]
    ;


### ══════════════════════════════════════════════════════════════════
### §6  RANGE / INDEX EXPRESSIONS
### ══════════════════════════════════════════════════════════════════

### Mirrors C### System.Range semantics.
### Examples:
###   1..3   slice from index 1 up to (not including) 3
###   ..2    from start to index 2
###   ^3..   from the third-from-last to end
###   ^1     single index from end (used for character / element access)
###   2      single index from start

range-expression
    = [ range-index ] ".." [ range-index ]   (* slice *)
    | range-index                             (* single index *)
    ;

range-index
    = [ "^" ] range-index-value
    ;

range-index-value
    = integer-literal
    | var-reference
    | method-call
    ;


### ══════════════════════════════════════════════════════════════════
### §7  PROPERTY-KEY EXPRESSIONS
### ══════════════════════════════════════════════════════════════════

### These productions are only valid on the left-hand (key) side of a
### JSON property entry.

key-expression
    = foreach-key          (* "#foreach(@x in …) into …"      *)
    | using-key            (* "#using(… as @x) into …"         *)
    | match-key            (* "#match(… as @x) into …"         *)
    | include-if-key       (* "#includeIf(…) into …"           *)
    | name-of-key          (* "#nameOf(@x)"                    *)
    | dual-position-key    (* "#joinWith(…)", "#valueOf(…)", … *)
    | match-arm-key        (* "#is(…)"  "#given(…)"  "#default()" *)
    | var-declaration-key  (* "@varName"                        *)
    | plain-string-key     (* ordinary JSON property name       *)
    ;

### ── §7.1  foreach ─────────────────────────────────────────────────

foreach-key
    = "#foreach" "(" foreach-binding "in" iterable-source ")"
      "into" output-target
    ;

### Binding: single variable, or value;index pair.
foreach-binding
    = var-name [ ";" var-name ]
    ;

iterable-source
    = json-path
    | var-reference
    ;

### ── §7.2  using ───────────────────────────────────────────────────

using-key
    = "#using" "(" using-source "as" var-name ")"
      "into" output-target
    ;

using-source
    = json-path
    | var-reference
    ;

### ── §7.3  match ───────────────────────────────────────────────────

match-key
    = "#match" "(" match-source "as" var-name ")"
      "into" output-target
    ;

match-source
    = json-path
    | var-reference
    ;

### ── §7.4  includeIf ───────────────────────────────────────────────

include-if-key
    = "#includeIf" "(" value-expression ")" "into" string-literal
    ;

### ── §7.5  nameOf ──────────────────────────────────────────────────

name-of-key
    = "#nameOf" "(" var-reference ")"
    ;

### ── §7.6  Dual-position methods ──────────────────────────────────

### Methods valid in both a property name and a property value; in a
### key, the result becomes the output property's name.  The arguments
### are value expressions as usual.
dual-position-key
    = "#" dual-position-method "(" [ argument-list ] ")"
    ;

dual-position-method
    = "valueOf" | "if" | "try" | "substring" | "joinWith"
    | "eval"                       (* UNSAFE, opt-in required *)
    ;

### ── §7.7  Match-arm keys (valid only inside a match-case-list) ────

match-arm-key
    = is-key
    | given-key
    | default-key
    ;

is-key
    = "#is" "(" is-pattern ")"
      [ "&&" "#given" "(" value-expression ")" ]  (* optional guard *)
    ;

given-key
    = "#given" "(" value-expression ")"
    ;

default-key
    = "#default" "(" ")"
    ;

### ── §7.8  Variable declaration (suppressed from output) ───────────

var-declaration-key
    = var-name
    ;

### ── §7.9  Plain JSON key ──────────────────────────────────────────

plain-string-key
    = string-literal
    ;

### ── §7.10  Shared: output-target ─────────────────────────────────

### "into" directs result to a named output property or an intermediate
### variable (which is then suppressed from the final JSON output).
output-target
    = string-literal   (* named output property — becomes a JSON key *)
    | var-name         (* intermediate variable, removed from output *)
    ;


### ══════════════════════════════════════════════════════════════════
### §8  PATTERN MATCHING
### ══════════════════════════════════════════════════════════════════

### The match-case-list is the array value associated with a match-key.
### Cases are evaluated top-to-bottom; the first truthy arm wins.

match-case-list
    = "[" [ match-case { "," match-case } ] "]"
    ;

### Each case is a single-property JSON object: key = arm, value = result.
### Any properties after the first are ignored when evaluating, and each is
### reported by validation (JLT569).
match-case
    = "{" match-arm-key ":" property-value "}"
    ;

### ── §8.1  is-pattern ──────────────────────────────────────────────

### Type literals match by runtime kind.
### Array and object patterns allow structural matching with discards
### and capture variables.  A regex literal, whether the whole pattern
### or a part of one, only matches a string: no other value is converted.
### A missing path is matched as null.

is-pattern
    = type-literal
    | array-pattern
    | object-pattern
    | regex-literal        (* matches a string it finds a match in     *)
    | pattern-capture      (* @name — matches anything, captures it;   *)
                           (* a declared variable matches its value.   *)
                           (* Never @name.prop or @name[i] (JLT604)    *)
    | scalar-pattern
    ;

type-literal
    = "object"
    | "array"
    | "string"
    | "integer"
    | "decimal"
    | "boolean"
    | "null"
    ;

### Array patterns match an array's elements in order, and must account
### for every one of them: [] matches an empty array, [_] exactly one
### element, [_, _] exactly two, and [_, _ in ..] two or more.
array-pattern
    = "[" [ array-pattern-element { "," array-pattern-element } ] "]"
    ;

array-pattern-element
    = array-pattern-single
    | array-pattern-segment
    ;

array-pattern-single
    = discard              (* _ — matches any single element           *)
    | pattern-capture      (* @name — captures value into a variable   *)
    | scalar-pattern       (* 'text', 42, true, null — exact match     *)
    | regex-literal        (* /^a/i — a string it finds a match in     *)
    | array-pattern        (* compared as a value                      *)
    | object-pattern       (* compared as a value                      *)
    ;

### A segment matches a run of one or more elements that each match its
### element (e.g. [1, 2 in ..^3, _, 5, 6] matches [1, 2, 2, 2, 2, 9, 5, 6]).
### Its range gives the run's bounds as indexes into the matched array:
### the end is excluded and "^" counts from the end.  An omitted start is
### where the previous part of the pattern ended, and must be when given
### (otherwise the pattern doesn't match); an omitted end is as far as the
### rest of the pattern allows, trying each place in turn.  A capture as
### the element is set to the run, as a new array (e.g. [1, @rest in ..]).
### A segment can only be an element of an array pattern in #is, at any
### depth.  An object or array as an element (or a segment's element) is
### a pattern of its own (e.g. [{ 'a': _ }] matches an array of one object
### with an "a" property).  Only a segment can have a range after "in".
array-pattern-segment
    = array-pattern-single "in" segment-range
    ;

segment-range
    = [ segment-bound ] ".." [ segment-bound ]
    ;

segment-bound
    = [ "^" ] value-expression
    ;

### Object patterns: empty {}, property-presence, value matching.
### Unspecified properties are ignored (open-world assumption).
object-pattern
    = "{" [ object-pattern-pair { "," object-pattern-pair } ] "}"
    ;

object-pattern-pair
    = string-literal ":" object-pattern-value
    ;

object-pattern-value
    = discard
    | pattern-capture
    | scalar-pattern
    | regex-literal
    | array-pattern
    | object-pattern
    ;

### A scalar-pattern matches an exact value.
scalar-pattern
    = string-literal
    | number-literal
    | boolean-literal
    | "null"
    ;

### Discard: matches any value, binds nothing.
discard
    = "_"
    ;

### Capture: matches any value and binds it to the variable for use
### in the arm's result expression.  Variables are populated in
### left-to-right, top-to-bottom pattern order within the arm.
pattern-capture
    = var-name
    ;


### ══════════════════════════════════════════════════════════════════
### §9  STATEMENT BLOCKS  (value of a using-key)
### ══════════════════════════════════════════════════════════════════

### The value paired with a using-key is a JSON array of statement
### strings.  Statements are only valid in this position and as the
### statements of a when-stmt.  They are never piped into, and any
### other kind of entry in the array is an error.

statement-block
    = "[" [ '"' statement '"' { "," '"' statement '"' } ] "]"
    ;

statement
    = remove-at-stmt
    | set-at-stmt
    | when-stmt
    | "(" statement ")"     (* parentheses are discarded *)
    ;

remove-at-stmt
    = "#removeAt" "(" var-path ")"
    ;

### set-at accepts any value-expression as its value argument, as long
### as it doesn't contain a statement at any depth.
set-at-stmt
    = "#setAt" "(" var-path "," set-at-value ")"
    ;

set-at-value
    = value-expression     (* includes var-references, method calls, literals *)
    ;

### when executes one or more statements conditionally.  Its condition
### may not contain a statement at any depth.
when-stmt
    = "#when" "(" value-expression "," statement { "," statement } ")"
    ;

### A var-path is the using-key's variable followed by dot-separated
### property steps (which may not yet exist — setAt creates missing
### nodes).  It has at least one step, and none of them are null-safe.
var-path
    = var-name "." property-name { "." property-name }
    ;


### ══════════════════════════════════════════════════════════════════
### §10  VARIABLES AND PATHS
### ══════════════════════════════════════════════════════════════════

### A var-reference may be used as a standalone expression (the variable
### itself), dereferenced further with dot-steps and null-safe steps, or
### indexed / sliced.  The variable itself and any dereferenced property
### can be indexed, as many times as needed, and the chain can carry on
### after it ("@x[0].name", "@x.rows[1][0].name").  A single index gives one
### element or character ("@x[1]" on [8, null] gives null, so
### "@x[1]?->#m()" skips #m); a range always gives an array or string,
### even when it holds only one element ("@x[1..2]" gives [null]).
### Indexing a null variable, or a null or missing property (JLT583), is
### an error, as is an index (JLT584) or range (JLT585) outside of the
### string or array.  A statement's path (e.g. in #setAt) can't be indexed.

var-reference
    = var-chain
    | sliced-variable
    ;

var-chain
    = var-name { index-suffix } { var-path-step }
    ;

sliced-variable
    = var-name index-suffix
    ;

### Dereferencing a property that doesn't exist gives null; dereferencing
### a property of a null or missing value is an error (JLT530) unless the
### step is null-safe.  As in C#, "?." guards only the value to its left,
### and when that value is null or missing it short-circuits the rest of
### the chain — further steps and any methods piped from it — giving null.
var-path-step
    = "." property-name { index-suffix }    (* ordinary property dereference  *)
    | "?." property-name { index-suffix }   (* null-safe property dereference *)
    ;

### A variable is a single "@" and a name that follows the rules of a C#
### identifier.  The name ends at the first character that can't be part of
### it, so "@a+1" is "@a" plus one.  An invalid name is reported as JLT582.
var-name
    = "@" var-identifier
    ;

var-identifier
    = var-identifier-start { var-identifier-start | var-identifier-part }
    ;

var-identifier-start
    = "_" | ? any Unicode letter (Lu, Ll, Lt, Lm, Lo) or letter number (Nl) ?
    ;

var-identifier-part
    = ? any Unicode decimal digit (Nd), connector (Pc), combining mark (Mn, Mc) or format character (Cf) ?
    ;

### JSON Path — RFC 9535 / Goessner path notation.  The path text is passed
### through to the JSON Path engine, which decides what's valid and reports
### JLT581 if it can't parse it.  Everything within square brackets is part
### of the path, including whitespace, "," and quoted text.  Outside of
### them, a path runs until whitespace or one of  , ) ] } + / = ! < > ? & |
### or "->", or a "*" that doesn't directly follow a ".".  A "-" is part of
### a name, so subtraction needs whitespace ("$.a - 1").  A name after a "."
### follows RFC 9535, so one that needs brackets ("$.first-name") is an error
### (JLT586) that suggests them ("$['first-name']").  A path
### that can match several values (one with a wildcard, filter, slice, union
### or recursive descent) always gives an array of its matches.  Jolt operators
### such as "?." and "->" can't apply to a path.  To pipe from a path or
### guard it against null, wrap it: "#valueOf($.a)?->#trim()",
### "#valueOf($.a) ?? 'default'".
json-path
    = "$" { path-step }
    ;

path-step
    = "." path-name                           (* child          *)
    | ".*"                                    (* wildcard       *)
    | ".." ( path-name | "*" )                (* recursive desc *)
    | "[" bracket-text "]"
    ;

path-name
    = path-name-char { path-name-char }
    ;

### RFC 9535 member-name-shorthand: no leading digit.
path-name-char
    = letter | digit | "_" | ? any non-ASCII character ?
    ;

bracket-text
    = { ? any character, with balanced "[", "]", "(" and ")" outside of quotes ?
      | "'" { ? any character, "\" escapes the next ? } "'"
      | '"' { ? any character, "\" escapes the next ? } '"'
      }
    ;


### ══════════════════════════════════════════════════════════════════
### §11  INLINE COMPLEX LITERALS
### ══════════════════════════════════════════════════════════════════

### Array and object literals may appear anywhere a value-expression
### is valid (including as arguments to method calls and as #transformWith
### parameter objects).  Array and object literals may also start a
### pipe chain (§3).

array-literal
    = "[" [ literal-element { "," literal-element } ] "]"
    ;

literal-element
    = value-expression
    ;

object-literal
    = "{" [ object-literal-pair { "," object-literal-pair } ] "}"
    ;

object-literal-pair
    = string-literal ":" value-expression
    ;


### ══════════════════════════════════════════════════════════════════
### §12  TERMINALS
### ══════════════════════════════════════════════════════════════════

identifier
    = letter { letter | digit | "_" }
    ;

### A dereferenced property name ends at whitespace or one of
### . ? , : [ ) ] } + - * / = ! < > & |  so that operators don't need
### whitespace ("@x.price-1", "@x.name??'none'").  A "-" followed by ">"
### starts a pipe ("@x.name->#trim()").  A property whose name contains
### one of those characters, such as a hyphen, can't be dereferenced.
property-name
    = property-name-char { property-name-char }
    ;

property-name-char
    = letter | digit | "_"
    ;

### Jolt string literals use single quotes inside expression strings.
### A single quote or a brace is included by writing it twice ("''",
### "{{" or "}}"), e.g. 'it''s' is the text it's and '\d{{3}}' is the
### text \d{3}.  A backslash is an ordinary character, e.g. 'C:\' is
### the text C:\ (written "('C:\\')" in a transformer's JSON, which
### escapes it).  A literal may be empty ('').  A backslash before a
### quote that ends a literal, followed by more text (e.g. 'it\'s'),
### is an error (JLT593), as the way quotes were escaped before.
###
### An expression between a single "{" and its "}" is interpolated:
### it's evaluated, and its value is written in its place as text, e.g.
### 'Hello {@x.name}!'.  Text is written as it is, a number as it is in
### JSON, a boolean as true or false, null (or a missing value) as
### nothing, and an object or array as its JSON.  The expression may
### hold string and object literals of its own, whose quotes and braces
### don't end it, and aren't doubled.  A single "}" in the text is an
### error (JLT592).
string-literal
    = "'" { string-char | interpolation } "'"
    ;

string-char
    = "''"
    | "{{"
    | "}}"
    | ? any character except "'", "{" and "}" ?
    ;

interpolation
    = "{" value-expression "}"
    ;

number-literal
    = integer-literal
    | decimal-literal
    ;

integer-literal
    = [ "-" ] digit { digit }
    ;

decimal-literal
    = [ "-" ] digit { digit } "." digit { digit }
    ;

boolean-literal
    = "true" | "false"
    ;

letter
    = "A" | … | "Z" | "a" | … | "z"
    ;

digit
    = "0" | … | "9"
    ;

json-number
    = (* standard JSON number — integer or floating point *)
    ;


### ══════════════════════════════════════════════════════════════════
### §13  LIBRARY METHOD CATALOGUE  (non-normative)
### ══════════════════════════════════════════════════════════════════
#
### All methods are invoked via the method-call production (§4).
### "λ" = accepts a lambda-expression argument.
### "R" = accepts a range-expression argument.
### "?" = argument is optional.
#
### ── Existence / Type Testing ──────────────────────────────────────
###   valueOf(path)
###   exists(path|expr)
###   isNull(path|expr)
###   isMissing(path)
###   isInteger(path|expr)
###   isString(path|expr)
###   isDecimal(path|expr)
###   isBoolean(path|expr)
###   isArray(path|expr)
###   isObject(path|expr)
###   isEmpty(path|expr)
###   any(path|expr [, λ?])
###   all(path|expr, λ)
###   count(path|expr, λ)
###   first(path|expr [, λ?])
###   last(path|expr [, λ?])
#
### ── String Methods ────────────────────────────────────────────────
###   toUpperCase(path|expr)
###   toLowerCase(path|expr)
###   trim(path|expr)
###   trimStart(path|expr)
###   trimEnd(path|expr)
###   padStart(path|expr, length [, padding])
###   padEnd(path|expr, length [, padding])
###   encodeAsBase64(path|expr)
###   encodeAsUrlSafeBase64(path|expr)
###   encodeAsUrl(path|expr)
###   decodeFromBase64(path|expr)
###   decodeFromUrl(path|expr)
###   replace(path|expr, old, new)
###   startsWith(path|expr, prefix)
###   endsWith(path|expr, suffix)
###   substring(path|expr, R)
###   isRegexMatch(path|expr, pattern)
###   regexReplace(path|expr, pattern, replacement)
###   joinWith(path|expr, delimiter)
###   splitOn(path|expr, delimiter)
###   append(path|expr, value {, value})
###   reverse(path|expr)
###   indexOf(path|expr, value | λ)
###   length(path|expr)
#
### ── Numeric / Conversion ──────────────────────────────────────────
###   toInteger(path|expr)
###   toDecimal(path|expr)
###   toBoolean(path|expr)
###   toString(path|expr)
###   roundTo(path|expr, places)
###   abs(path|expr)
###   floor(path|expr)
###   ceiling(path|expr)
###   max(path|expr [, λ?])
###   min(path|expr [, λ?])
###   sum(path|expr [, λ?])
###   average(path|expr [, λ?])
#
### ── Date / Time ───────────────────────────────────────────────────
###   currentDateTime()
###   currentDateTimeUtc()
###   parseDateTime(path|expr [, format])
###   formatDateTime(path|expr, format)
###   addYears(path|expr, n)
###   addMonths(path|expr, n)
###   addDays(path|expr, n)
###   addHours(path|expr, n)
###   addMinutes(path|expr, n)
###   addSeconds(path|expr, n)
###   toEpoch(path|expr)
###   ticksBetween(path|expr, path|expr)
#
### ── Array / Sequence ──────────────────────────────────────────────
###   slice(path|expr, R)
###   flatten(path|expr)
###   contains(path|expr, value)
###   distinct(path|expr [, λ?])
###   where(path|expr, λ)
###   select(path|expr, λ)
###   orderBy(path|expr [, λ?])
###   orderByDesc(path|expr [, λ?])
###   take(path|expr, count)
###   skip(path|expr, count)
###   chunk(path|expr, size)
###   union(path|expr, path|expr)
###   intersect(path|expr, path|expr)
###   except(path|expr, path|expr)
###   takeWhile(path|expr, λ)
###   skipWhile(path|expr, λ)
###   reduce(path|expr, λ(@acc;@cur) [, seed])
###   zip(path|expr, path|expr, λ(@x;@y))
###   keysFrom(path|expr)
###   valuesFrom(path|expr)
###   groupBy(path|expr, λ)
###   summarizeWith(path|expr, λ)
###   merge(path|expr {, path|expr})
###   append(path|expr {, value})
#
### ── Control Flow ──────────────────────────────────────────────────
###   if(cond, then-expr, else-expr)
###   includeIf(cond) into 'name'  — key-position only
###   try(expr, λ(@e))
###   nameOf(@var)                 — key-position only
#
### ── Pattern Matching ─────────────────────────────────────────────
###   match(path|var as @x) into target  — key-position only
###   is(pattern)                         — match-arm key only
###   given(expr)                         — match-arm key only
###   default()                           — match-arm key only
#
### ── Mutation Statements (using-block and when statements only) ───
###   removeAt(@x.path)
###   setAt(@x.path, value-expression)
###   when(cond, stmt {, stmt})
#
### ── Composition ───────────────────────────────────────────────────
###   transformWith(path|expr, 'name' [, object-literal])
###   foreach(binding in source) into target   — key-position only
###   using(source as @var) into target        — key-position only
###   eval(expr)                               — UNSAFE, opt-in required


### ══════════════════════════════════════════════════════════════════
### §14  OPERATOR PRECEDENCE  (normative — from the README table)
### ══════════════════════════════════════════════════════════════════
#
### Higher level = tighter binding.  The grammar in §2 encodes these
### levels directly through the nesting of expression non-terminals.
#
###  Level │ Operator(s)         │ Notes
###  ──────┼─────────────────────┼────────────────────────────────────
###    0   │  ??                 │ null-coalescing (lowest precedence;
###         │                     │ right side evaluated only when needed)
###    1   │  ||                 │ logical OR (short-circuits on true)
###    2   │  &&                 │ logical AND (short-circuits on false)
###    3   │  ==  !=             │ equality
###    4   │  <  >  <=  >=       │ relational
###    5   │  +  -               │ addition / subtraction
###         │                     │ (+  also overloaded as string concat)
###    6   │  *  /               │ multiplication / division
###    7   │  !  (unary prefix)  │ logical NOT (highest operator; negates
###         │                     │ a single postfix-expr, see §2)
#
### Not in the README table: the postfix forms "->", "?->", "." , "?."
### and "[…]" (§3, §10) are part of the operand itself, so they bind
### tighter than every operator above — "!@x->#isEmpty()" negates the
### result of the whole pipe chain.


### ══════════════════════════════════════════════════════════════════
### §15  RESERVED IMPLICIT VARIABLES
### ══════════════════════════════════════════════════════════════════
#
### @params  — injected automatically when a sub-transformer is invoked
###            via #transformWith(path, 'Name', { … }); contains the object
###            literal passed as the third argument.  Not user-declarable.


### ══════════════════════════════════════════════════════════════════
### §16  DESIGN NOTES AND OPEN QUESTIONS
### ══════════════════════════════════════════════════════════════════
#
### [N-1]  MULTI-VARIABLE LAMBDAS (NEW)
###        The updated README shows that lambda-params now officially
###        supports two variables separated by a semicolon:
###          @x;@y : body
###        for #reduce, #zip, and two-parameter external Func<,> methods.
###        The grammar in §5 captures this.  The previous revision only
###        documented single-variable lambdas in this position.
#
### [N-2]  TWO-PARAMETER EXTERNAL Func<> LAMBDAS (NEW)
###        External methods may declare a Func<T1,TResult> or
###        Func<T1,T2,TResult> parameter.  The latter uses the
###        @x;@y : body form.  Up to two generic type parameters are
###        currently supported; the docs note that higher arities may
###        be added in a future release.
#
### [N-3]  PATTERN MATCHING (NEW)
###        #match / #is / #given / #default form a complete new
###        key-position construct.  Several sub-features deserve
###        explicit callout:
#
###        (a) Guard clauses: #is(…) && #given(…) in the same key is
###            documented by example but the exact precedence of the
###            && within a key string (versus within an expression
###            string) should be clarified.  The grammar models it as
###            a special production on is-key rather than a plain
###            binary expression to make the intent unambiguous.
#
###        (b) Capture variables in patterns are populated left-to-right
###            within a single arm and are scoped to that arm's result
###            expression only.  They shadow outer variables of the
###            same name within the arm.
#
###        (c) Discard semantics: _ in an array pattern matches exactly
###            one element, wherever it is.  A run of elements is matched
###            with a segment, such as _ in .. for one or more elements
###            (earlier versions read a trailing _ as "one or more").
#
###        (d) Object patterns use an open-world assumption: extra
###            properties on the subject object are silently ignored.
#
### [N-4]  #setAt VALUE ARGUMENT EXTENDED (NEW)
###        The updated README shows that the value argument of #setAt
###        may now be an outer-scope variable (@newValue) or a full
###        method call (#valueOf(…)), not only a literal.  The grammar
###        uses value-expression to reflect this.
#
### [N-5]  #take AND #skip (NEW)
###        Simple count-based equivalents of #takeWhile / #skipWhile,
###        added to the library method table.
#
### [N-6]  #reduce AND #zip (NEW)
###        Both take two-parameter lambdas (@acc;@current and @x;@y
###        respectively).  #reduce also accepts an optional seed value
###        as a third argument.
#
### [N-7]  #keysFrom AND #valuesFrom (NEW)
###        Complement to the existing object-handling methods.
#
### [N-8]  #isObject (NEW)
###        Added alongside the existing #isArray, #isString, etc.
#
### [N-9]  AGGREGATE LAMBDA OVERLOADS (NEW)
###        #max, #min, #sum, #average now optionally accept a projection
###        lambda as a second argument, consistent with #where / #select.
#
### [N-10] DISAMBIGUATION: @x.otherComplexObject (FIXED)
###        The previous README contained "@.otherComplexObject" (missing
###        the variable name) in a #when example; the updated README
###        corrects this to "@x.otherComplexObject".  The grammar's
###        var-path production was already correct.
#
### [N-11] SHORT-CIRCUIT EVALUATION (CLARIFIED)
###        The updated README explicitly states that || short-circuits on
###        the first true and && short-circuits on the first false.  This
###        is a semantic property and does not change the grammar, but
###        is worth noting for implementors.
#
### [N-12] CAMEL-CASE SERIALIZATION OF EXTERNAL TYPES (CLARIFIED)
###        Custom C### types returned by external methods are serialized
###        using camel-case property names.  Grammar-neutral; relevant
###        to runtime implementors.
#
### [N-13] NULL-CONDITIONAL PIPE ?-> (NEW)
###        pipe-operator (§3) adds "?->" alongside "->".  When the piped
###        value is null or missing, the call and every later call in the
###        same chain are skipped and the chain gives null.  Skipping
###        stops at the end of the chain: when the chain is another
###        method's argument, that method is still called with null.
#
### [N-14] MORE PIPE SOURCES (NEW)
###        A pipe chain may now start from an object literal, a
###        parenthesized expression, a dereferenced variable property
###        ("@x.name->#trim()") or an indexed / sliced variable
###        ("@x[1..]?->#length()"), as well as the existing method calls,
###        variables and array literals.  pipe-source (§2) lists these.
###        JSON paths still cannot start a chain, and the pipe target
###        always begins with "#" (the previous revision omitted it from
###        pipe-suffix).
#
### [N-15] NULL-SAFE DEREFERENCE ALIGNED WITH C# (CHANGED)
###        "?." now short-circuits the rest of its chain, including any
###        methods piped from it, rather than only the next step.  Each
###        "?." still guards only the value to its left.  "?." is a
###        variable dereference only; the previous revision also listed
###        it as a JSON path step, which the parser does not support.
#
### [N-16] PROPERTY NAMES WITH HYPHENS (CLARIFIED)
###        Dereferenced property names use property-name (§12), which
###        allows "-", rather than identifier.
#
### [N-17] DUAL-POSITION METHODS (CORRECTED)
###        #valueOf, #if, #try, #substring and #eval are valid in a
###        property name as well as #joinWith; §7.6 now covers them all.
#
### [N-18] #transformWith, NOT #transform (CORRECTED)
###        The library registers the composition method as
###        #transformWith; §13 and §15 now use that name.  #orderBy and
###        #orderByDesc take an optional key lambda, and #valueOf takes
###        only a path.
#
### [N-19] JSON PATHS READ AS A WHOLE (CHANGED)
###        A path no longer ends at whitespace, "," or ")" within square
###        brackets, so filters, unions and quoted names can be written
###        directly.  Outside of brackets, it also ends at "]", "}" and
###        operators, so "[$.a,$.b]" and "($.a+1)" work.  A name containing
###        one of those characters needs bracket notation ("$['a+b']").  A
###        path that can't be parsed is now an error (JLT581), which the
###        validator reports as well.
#
### [N-20] ONE JSON PATH ENGINE (CHANGED)
###        Both JSON libraries now evaluate paths using RFC 9535, instead of
###        the Newtonsoft provider using its own path syntax.  A path that can
###        match several values always gives an array, and the path of a
###        #foreach searches outward from the current loop element with both.
###        A name after a "." that RFC 9535 doesn't allow, such as one with a
###        hyphen, is an error (JLT586) that points to bracket notation.
#
### [N-21] VARIABLE NAMES RESTRICTED (CHANGED)
###        A variable name follows the rules of a C# identifier and ends at the
###        first character that can't be part of it, so operators no longer
###        need whitespace after a variable ("@a+1", "@a??1").  A dereferenced
###        property name also ends at an operator ("@a.b*2", "@a.b??1"),
###        including "-", so it can no longer contain a hyphen ("@a.b-1" is a
###        subtraction).
#
### [N-22] DEREFERENCED PROPERTIES CAN BE INDEXED (NEW)
###        Any property in a dereference chain can be indexed or sliced, more
###        than once, and the chain can continue after it ("@x.rows[1][0].n").
###        So can the variable itself ("@x[0].n").  An index or range outside
###        of the string or array is an error (JLT584, JLT585).
