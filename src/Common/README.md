# Common

Internal source shared by the Sight packages (XLSight, DocSight, PptSight). This folder is **not a project
and not a package**: each consuming project compiles these files into its own assembly as
`internal` types, so every product has its own copy. A product compiles only the folders it links,
but DocSight links everything, so a new file here always compiles into DocSight:

```xml
<!-- XLSight: packaging only; it keeps its own worksheet scanner. -->
<Compile Include="..\Common\CommonThrow.cs;..\Common\Packaging\*.cs" LinkBase="Common" />

<!-- DocSight: every area. -->
<Compile Include="..\Common\**\*.cs" LinkBase="Common" />

<!-- PptSight: an explicit list of the areas it uses (Common/*/ folders). -->
<Compile Include="..\Common\CommonThrow.cs;..\Common\Packaging\*.cs;..\Common\Xml\*.cs;..\Common\Text\*.cs;..\Common\Office\*.cs;..\Common\Markdown\*.cs;..\Common\Tables\*.cs;..\Common\Charts\*.cs;..\Common\Equations\*.cs;..\Common\Diagrams\*.cs;..\Common\Hashing\*.cs;..\Common\Archives\*.cs;..\Common\Images\*.cs" LinkBase="Common" />
```

## Areas

| Folder | Namespace | Content | Linked by |
|--------|-----------|---------|-----------|
| `CommonThrow.cs`, `Packaging/` | `Sight.Common`, `Sight.Common.Packaging` | Package opening, entry streams, seekable backing | XLSight, DocSight, PptSight |
| `Xml/` | `Sight.Common.Xml` | The streaming XML lexer, attribute reader, encoding detection and transcoding to UTF-8, UTF-8 text helpers | DocSight, PptSight |
| `Text/` | `Sight.Common.Text` | Byte-level white space tests, pooled array growth, UTF-8 cuts at a byte limit | DocSight, PptSight |
| `Office/` | `Sight.Common.Office` | Encrypted-package probe, relationship target resolution | DocSight, PptSight |
| `Markdown/` | `Sight.Common.Markdown` | The inline buffer and renderer, escaping, block writer, output gate | DocSight, PptSight |
| `Tables/` | `Sight.Common.Tables` | Table buffer, header promotion, table writer | DocSight, PptSight |
| `Equations/` | `Sight.Common.Equations` | OMML to LaTeX writer, derived from anydoc (MIT) | DocSight, PptSight |
| `Charts/` | `Sight.Common.Charts` | Chart part reader: title, series, categories, values, scatter points, number formats into a buffer | DocSight, PptSight |
| `Hashing/` | `Sight.Common.Hashing` | CRC-32 of zip entries, vectorized, ported from System.IO.Hashing (MIT) | DocSight, PptSight |
| `Archives/` | `Sight.Common.Archives` | Part-name index, zip archive with lookup, file handle stream, the pool that lends archives to concurrent operations | DocSight, PptSight |
| `Images/` | `Sight.Common.Images` | Verified copy of an image entry (size, CRC-32, cap), part names, media types, destination lookup | DocSight, PptSight |
| `Diagrams/` | `Sight.Common.Diagrams` | SmartArt data part reader: the text of each point, and optionally its structure, into a sink | DocSight, PptSight |

The Markdown, Tables and Equations areas came from DocSight. They keep what its Word input needed, as
generic Markdown facilities: bookmark anchors, comment blocks, field flags and `MD-*` rule ids in
comments. A product without such a concept does not call those members.

## Seams

A seam is an interface or partial method that the product implements. Each one is described in the XML
documentation of the type.

- `CommonThrow` (`CommonThrow.cs`), `ImageThrow` (`Images/ImageThrow.cs`): partial methods that make the product's exception. Products implement them in `src/<Product>/Internal/*Throw.<Product>.cs`, and `tests/Common.Tests` in `*Throw.Tests.cs`.
- `IPooledPackage<TPackage>` (`Archives/IPooledPackage.cs`): the package type that `ArchivePool` lends.
- `IChartXml` (`Charts/IChartXml.cs`), `IDiagramXml` (`Diagrams/IDiagramXml.cs`): the product's XML reader for the chart and diagram readers.
- `IDiagramSink` (`Diagrams/IDiagramSink.cs`): receives the text, and for a sink that asks for it the structure, of a diagram.
- `NoticeFormatter` (`Markdown/NoticeFormatter.cs`): writes the truncation notice of `OutputGate`.
- `TableLimits`, `ChartLimits`, `ChartOptions`, `DiagramLimits`: the memory bounds and switches that a product passes in.

## Rules

- Namespace `Sight.Common.<Area>`; no public types.
- No product-specific concepts (workbooks, sheets, documents, slides) in the code of a shared area. The
  Markdown areas above are the exception. Comments should use neutral words too.
- Throw through `CommonThrow` or the area's own throw partial, so callers keep their own exception types.
- Only leaf product assemblies (XLSight, DocSight, PptSight) link this folder. Satellite packages such as
  XLSight.Layout already see XLSight's copy through `InternalsVisibleTo`; linking again would
  raise CS0436.
- No project may see the internals of two products, because both copies of a Common type would
  then be visible (CS0433). Grant `InternalsVisibleTo` per product, and give each product its own
  test and benchmark projects.

## Adding a file or area

1. A file in an existing folder needs no project change: DocSight and `tests/Common.Tests` link by glob.
2. A new area gets its own folder and the namespace `Sight.Common.<Area>`. Add the folder to the explicit
   list in `src/PptSight/PptSight.csproj`, and to XLSight's only when XLSight needs it.
3. Add a row to the area table above.
4. Add tests in `tests/Common.Tests` for format-neutral behavior. Test product wording in the product's tests.
5. A new throw partial needs an implementation in each product that links the area and in `tests/Common.Tests`. Otherwise those projects stop compiling.
6. Code ported from another project needs its notice in `THIRD-PARTY-NOTICES.txt` of every product that links it. DocSight and PptSight ship one for Equations (anydoc) and Hashing (dotnet/runtime).

Do not add to `CommonThrow.cs` or `Packaging/`. XLSight links them, so a new partial method would need an
implementation there, and the output of XLSight must not move.

## Changing Common safely

`tests/Common.Tests` covers `Markdown/`, `Tables/` (row cursor), `Xml/`, `Office/`, `Packaging/`,
`Equations/`, `Charts/` (number formats only) and the throw seams. `Text/`, `Hashing/`, `Archives/`,
`Diagrams/` and `Images/` have only the tests of the products.

1. Build `dotnet build XLSight.slnx`. Warnings are errors in every product, and DocSight compiles every file.
2. Run each test project with `--project` (Common.Tests, XLSight.Tests, DocSight.Tests, PptSight.Tests). A pass has a non-zero `total`.
3. The golden tests compare converted fixtures with expected Markdown: `tests/DocSight.Tests/Markdown/GoldenTests.cs` and `tests/PptSight.Tests/Golden`.
4. The corpus tests skip without a corpus. DocSight's run with `SIGHT_CORPUS=1` and `~/.cache/sight-corpus/docx`. PptSight's property tests run when `PPTSIGHT_PROPERTY_LIST` names a deck list, over `~/.cache/sight-corpus/pptx`.
5. When you change generics or a seam, publish `tests/PptSight.AotSmoke` in Release. It must have 0 warnings.
6. A refactor must keep the output of each product byte-identical. Convert the same corpus with a build from before the change and a build from after it, and compare every output file. Do not sample.
