# Create a transformer

**Jolt: New Transformer** asks for a name, then creates two files in the folder you chose in the Explorer (or the current file's folder):

* `orders.jolt.json`, a sample transformer
* `.jolt/orders/example.input.json`, an input file to preview it with

```json
{
    "customer": "#valueOf($.customer.name)->#toUpperCase()",
    "@items": "#valueOf($.order.items)",
    "itemCount": "#length(@items)",
    "#foreach(@item in @items) into 'lines'": [
        {
            "sku": "@item.sku",
            "total": "@item.price * @item.quantity"
        }
    ]
}
```

Each property's value says how to produce it from the source document:

* `$.customer.name` is a **JSON Path** into the source document.
* `#toUpperCase()` is a standard library **method**, and `->` **pipes** a value into it.
* `"@items"` declares a **variable**, which isn't part of the output, for the properties after it.
* `#foreach` produces an array with an item for each one in the source.

You can also create a transformer from **File > New File...**, or by right-clicking a folder in the Explorer.
