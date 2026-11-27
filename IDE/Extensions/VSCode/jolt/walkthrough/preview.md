# See what it produces

Click **Open Preview to the Side** in a transformer's title bar. The preview shows the output for one of its input files, and runs again as you edit the transformer or the input file, saved or not.

An input file holds the source document in `input`. Your application's custom methods can't run in the editor, so `mocks` gives the value that each one returns:

```json
{
    "input": { "order": { "country": "DE" } },
    "mocks": {
        "lookupRegion": { "returns": "EMEA" }
    }
}
```

The lenses at the top of the preview switch between a transformer's input files or create another. Once the output looks right, **Save as Expected** keeps it. From then on, the preview tells you whether later runs still match it.

A transformer's input files also complete and check its JSON Paths. After `$.order.`, the properties found in them are offered.
