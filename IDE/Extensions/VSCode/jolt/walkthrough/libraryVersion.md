# Match your application's Jolt version

The extension validates and previews transformers with the Jolt library it includes. The **{ }** item in the status bar (the language status) shows which version is used.

When the workspace's .NET projects use another version of the Jolt NuGet package, you're told. **Use Jolt X** then uses that version from your NuGet package cache, as long as it has the same major version as the included one. You can also point the `jolt.library.path` setting at any `Jolt.dll`.

**Jolt: Use the Included Jolt Library** switches back.
