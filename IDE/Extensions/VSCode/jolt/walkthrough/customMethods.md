# Describe your application's methods

Your application can give Jolt its own methods, and other transformers to call by name with `#transformWith()`. List them in a `.jolt/methods.json` file, in the transformers' folder or any folder above it.

**Jolt: Create Methods File** creates one in the folder you choose. It lists the custom methods and transformers that the transformers in and below that folder already use, with each method's parameters taken from a call to it. If the folder already has one, the missing names are added to it. Fill in each method's description, and anything else you know about it:

```json
{
    "transformers": [
        "address",
        { "name": "person", "path": "shared/person.jolt.json" }
    ],
    "methods": [
        {
            "name": "lookupRegion",
            "description": "Gets the sales region of a country.",
            "returnType": "string",
            "parameters": [{ "name": "country", "kind": "value" }]
        }
    ]
}
```

The listed methods are then completed and documented like the standard library. A call to a method that isn't listed is reported, and its quick fix (`Ctrl+.`) adds the method to the file. Give a transformer's `path` when its file isn't named after it, so that **Go to Definition** and the preview can find it.
