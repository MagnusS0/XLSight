# Common

Internal source shared by the Sight packages (XLSight, DocSight). This folder is **not a project
and not a package**: each consuming project compiles these files into its own assembly as
`internal` types. A consumer links only the areas it uses, so a change in one area does not
change the other packages:

```xml
<!-- XLSight: packaging only; it keeps its own worksheet scanner. -->
<Compile Include="..\Common\CommonThrow.cs;..\Common\Packaging\*.cs" LinkBase="Common" />

<!-- DocSight: packaging and the XML lexer. -->
<Compile Include="..\Common\**\*.cs" LinkBase="Common" />
```

This is the pattern dotnet/runtime uses for `src/libraries/Common/src` and aspnetcore uses for
`src/Shared`. Every consumer gets its own copy of these internal types.

Rules:

- Namespace `Sight.Common.<Area>`; nothing here is public.
- No format-specific concepts (workbooks, sheets, documents). Throw through `CommonThrow`, which
  each consumer implements so callers keep their own exception types.
- Only leaf product assemblies (XLSight, DocSight) link this folder. Satellite packages such as
  XLSight.Layout already see XLSight's copy through `InternalsVisibleTo`; linking again would
  raise CS0436.
- No project may see the internals of two products, because both copies of a Common type would
  then be visible (CS0433). Grant `InternalsVisibleTo` per product, and give each product its own
  test and benchmark projects.
- Test format-neutral behavior in `tests/Common.Tests`, which compiles this folder directly and
  references no product. Test product wording, such as `CommonThrow` messages, in the product's
  own tests.
