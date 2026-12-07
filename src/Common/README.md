# Common

Internal source shared by the Sight packages (XLSight, DocSight). This folder is **not a project
and not a package**: each consuming project compiles these files into its own assembly as
`internal` types:

```xml
<Compile Include="..\Common\**\*.cs" LinkBase="Common" />
```

This is the pattern dotnet/runtime uses for `src/libraries/Common/src` and aspnetcore uses for
`src/Shared`. Because every consumer gets its own copy of these internal types, no project may
see the internals of two consumers at once (CS0433); grant `InternalsVisibleTo` per product.

Rules:

- Namespace `Sight.Common.<Area>`; nothing here is public.
- No format-specific concepts (workbooks, sheets, documents). Throw through `CommonThrow`, which
  each consumer implements so callers keep their own exception types.
- Only leaf product assemblies (XLSight, DocSight) link this folder. Satellite packages such as
  XLSight.Layout already see XLSight's copy through `InternalsVisibleTo`; linking again would
  raise CS0436.
- No project may see the internals of two products: DocSight's tests never reference XLSight.
- Tests live in `tests/Common.Tests`, which compiles this folder directly.
