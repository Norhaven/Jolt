# Write and reshape expressions

Type `#` for methods, `@` for variables, or `.` after a path for the properties in your input files. Signature help shows each method's parameters as you type, and hovering over a method, variable, or path describes it.

Refactorings work on the code at the cursor, so **Try Refactorings** opens a sample transformer (unsaved, so nothing in your workspace changes) with the **Refactor...** menu open on its first one:

```json
{
    "@items": "#valueOf($.order.items)",
    "customer": "#toUpperCase(#trim($.customer.name))",
    "itemCount": "#length(@items)",
    "total": "#sum(@items, @x: @x.price * @x.quantity)"
}
```

* **Convert to pipe:** with the cursor on `toUpperCase`, `#toUpperCase(#trim($.customer.name))` becomes `#trim($.customer.name)->#toUpperCase()`. On a piped call, **Convert to nested call** turns it back.
* **Inline variable:** with the cursor on `@items`, each use of it is replaced with `#valueOf($.order.items)`, and its declaration is removed.
* **Extract to variable:** select `@x.price * @x.quantity`. It can't be extracted, since it uses the lambda's `@x`, and the menu says why. Select `#length(@items)` instead to declare it as a variable before its property. The rename box opens on the new variable straight away.

In your own transformers, use **Refactor...** (`Ctrl+Shift+R`) or the light bulb. A refactoring that would change what the transformer does isn't applied. Instead, the Refactor menu shows why.
