# Rask.Wire

The primitives Rask's **generated wire codecs** are written against. You do not normally call these
yourself — a source generator emits the code that does — but the package is public because that
generated code lands in *your* compilation and has to have something to call.

Three things live here:

- **`WireJson`** — reflection-free readers and writers over `Utf8JsonReader`/`Utf8JsonWriter`, one per
  primitive shape. Each reader takes the property name it is reading so a mismatch reports *"wire said
  X, expected Y"* naming the property, rather than a stack trace from inside the serializer. They live
  in a package instead of being emitted so the message is written once and the generated file stays
  readable.
- **`RemoteFile`** — a file travelling *to* a server. The carrier only: a message declares the
  app-level file type, and the generated codec adapts it.
- **`FileDownload`** — a file travelling *back*. Named this rather than `FileResult` so it does not
  collide with `Microsoft.AspNetCore.Mvc` in an app that has both.

## Why it is its own package

The `[OffThread]` codec of the `Rask` package is generated against these primitives, and the accounts battery (`Rask.Auth`,
`Rask.Auth.Client`) speaks the same wire without taking a mediator. Duplicating these types would put
two of each on the path of an app using both.

No reflection and no assembly scanning, so it publishes clean under the WASM/AOT trimmer.

Documentation: <https://rask.sh>
