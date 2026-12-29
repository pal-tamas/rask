# Validation

## A rejected request

In process, a failure reaches the caller as an `UnprocessableContent` whose `Errors` are grouped by
field, with the empty key holding rules about the request as a whole. It also names its fields for a form
(`IFieldFailures`): let it out of a `Form`'s submit handler and each message is shown under the field it is
about, when the form's model is the request — the field names are the request's property paths.

Over a [minimal API endpoint](http-endpoints.md) it becomes **422** `application/problem+json`:

```json
{
  "type": "https://github.com/pal-tamas/rask/blob/main/docs/validation.md#rejected",
  "title": "Validation failed",
  "status": 422,
  "errors": {
    "Product": ["No such product."],
    "Quantity": ["Quantity must be at least 1."]
  }
}
```

The `type` is stable across releases, so it is the right thing for a client to branch on.

Note that this is the one failure whose text crosses the wire. A handler exception is opaque by
default because its message is written for an operator and routinely names tables, paths and
credentials; a validation message is the opposite — it was authored to be shown to whoever sent the
request.

Inside a form nobody catches it. A submit handler that throws an exception carrying field failures
leaves each message [under its field](forms-validation.md#the-database-said-no).

What raises it:

- a body's value object that refused a value as the body was read
- a model's own `Rules()` that yielded a problem
- a save that a rule refused — `Saving()`, a bare column's limit — or that violated a [unique](tables.md#what-needs-no-line)
  value — under its field

A delete of a row that is still referenced —
[`OnDelete(behavior, "…")` or Rask's own sentence](references.md#when-the-other-is-deleted) — is no
`UnprocessableContent` but an `InUse` (a `Conflict`, **409**), its sentence under the empty key, because it is about
no field.

