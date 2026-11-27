# Check every transformer

As you type, the Jolt library checks each open transformer, and its problems are underlined and listed in the **Problems** panel. They include syntax errors, unknown methods, undeclared variables, and transformer names that no methods file lists.

**Jolt: Validate All Transformers** checks every transformer in the workspace, including those that aren't open. Their problems are kept up to date as the files change.

To always check the whole workspace, turn on the `jolt.validation.allTransformers` setting.

Many problems have a quick fix (`Ctrl+.`), such as changing a misspelled method to the one it's close to.
