using System;

namespace Jolt.Library
{
    /// <summary>
    /// Represents the types of value in Jolt that a library method's parameter accepts or that the method returns,
    /// which can be combined when there's more than one (e.g. <c>String | Array</c> for a method that works on either).
    /// </summary>
    /// <remarks>
    /// For a parameter, these describe the value its argument resolves to, whether it's written as a literal, a JSON
    /// path, a variable or an expression. They're read by the language metadata generator from
    /// <see cref="JoltSupportedTypesAttribute"/> to give type hints in the editor and the docs.
    /// </remarks>
    [Flags]
    internal enum JoltTypes
    {
        None = 0,

        /// <summary>A JSON string.</summary>
        String = 1 << 0,

        /// <summary>A JSON number without a fractional part (e.g. 42).</summary>
        Integer = 1 << 1,

        /// <summary>A JSON number with a fractional part (e.g. 1.5).</summary>
        Decimal = 1 << 2,

        /// <summary>A JSON boolean.</summary>
        Boolean = 1 << 3,

        /// <summary>A JSON array.</summary>
        Array = 1 << 4,

        /// <summary>A JSON object.</summary>
        Object = 1 << 5,

        /// <summary>A JSON null, for a parameter that accepts it rather than treating it as an error, or a method that can return it.</summary>
        Null = 1 << 6,

        /// <summary>
        /// A JSON string that holds a date and time (e.g. "2024-01-15" or "2024-01-15T10:30:00+02:00"), for a
        /// parameter that parses it as one rather than accepting any string, or a method that gives one.
        /// </summary>
        DateTimeString = 1 << 7,

        /// <summary>
        /// A JSON array of groups, each an object with a "key" and its "results", as #groupBy gives it, for a parameter
        /// that needs one rather than accepting any array, or a method that gives one.
        /// </summary>
        GroupedArray = 1 << 8,

        /// <summary>The 'string' type keyword, as #is matches a value's type against it.</summary>
        StringType = 1 << 9,

        /// <summary>The 'integer' type keyword, as #is matches a value's type against it.</summary>
        IntegerType = 1 << 10,

        /// <summary>The 'decimal' type keyword, as #is matches a value's type against it.</summary>
        DecimalType = 1 << 11,

        /// <summary>The 'boolean' type keyword, as #is matches a value's type against it.</summary>
        BooleanType = 1 << 12,

        /// <summary>The 'null' type keyword, as #is matches a value's type against it.</summary>
        NullType = 1 << 13,

        /// <summary>The 'object' type keyword, as #is matches a value's type against it.</summary>
        ObjectType = 1 << 14,

        /// <summary>The 'array' type keyword, as #is matches a value's type against it.</summary>
        ArrayType = 1 << 15,

        /// <summary>
        /// A regex literal (e.g. <c>/^\d{3}$/i</c>), for a parameter that takes a pattern. It isn't a JSON value, so
        /// it isn't part of <see cref="Any"/>, and it can only be given as the argument for a parameter that accepts it.
        /// </summary>
        Regex = 1 << 16,

        /// <summary>Any JSON number.</summary>
        Number = Integer | Decimal,

        /// <summary>Any JSON value other than null.</summary>
        Any = String | Number | Boolean | Array | Object | DateTimeString | GroupedArray,

        /// <summary>Any JSON value, including null.</summary>
        AnyOrNull = Any | Null,

        /// <summary>
        /// Any of the type keywords, which aren't JSON values and so aren't part of <see cref="Any"/>.
        /// </summary>
        AnyType = StringType | IntegerType | DecimalType | BooleanType | NullType | ObjectType | ArrayType
    }
}
