# Common

Internal source shared by the Sight packages (XLSight, DocSight, PptSight). This folder is **not a project
and not a package**: each consuming project compiles these files into its own assembly as
`internal` types. A consumer links only the areas it uses, so a change in one area does not
change the other packages:

```xml
<!-- XLSight: packaging only; it keeps its own worksheet scanner. -->
<Compile Include="..\Common\CommonThrow.cs;..\Common\Packaging\*.cs" LinkBase="Common" />

<!-- DocSight: every area. -->
<Compile Include="..\Common\**\*.cs" LinkBase="Common" />

<!-- PptSight: an explicit list of the areas it uses (Common/*/ folders). -->
<Compile Include="..\Common\CommonThrow.cs;..\Common\Packaging\*.cs;..\Common\Xml\*.cs;..\Common\Text\*.cs;..\Common\Office\*.cs;..\Common\Markdown\*.cs;..\Common\Tables\*.cs;..\Common\Charts\*.cs;..\Common\Equations\*.cs;..\Common\Diagrams\*.cs;..\Common\Hashing\*.cs;..\Common\Archives\*.cs;..\Common\Images\*.cs" LinkBase="Common" />
```

Every consumer gets its own copy of these internal types.

Areas:

| Folder | Namespace | Content | Linked by |
|--------|-----------|---------|-----------|
| `CommonThrow.cs`, `Packaging/` | `Sight.Common`, `Sight.Common.Packaging` | Package opening, entry streams, seekable backing | XLSight, DocSight, PptSight |
| `Xml/` | `Sight.Common.Xml` | The streaming XML lexer and UTF-8 text helpers | DocSight, PptSight |
| `Text/` | `Sight.Common.Text` | Byte-level white space tests, pooled array growth | DocSight, PptSight |
| `Office/` | `Sight.Common.Office` | Encrypted-package probe, relationship target resolution | DocSight, PptSight |
| `Markdown/` | `Sight.Common.Markdown` | The inline buffer and renderer, escaping, block writer, output gate | DocSight, PptSight |
| `Tables/` | `Sight.Common.Tables` | Table buffer, header promotion, table writer | DocSight, PptSight |
| `Equations/` | `Sight.Common.Equations` | OMML to LaTeX writer | DocSight, PptSight |
| `Charts/` | `Sight.Common.Charts` | Chart part reader: title, series names, categories, values, scatter points, category levels and number formats into a buffer | DocSight, PptSight |
| `Hashing/` | `Sight.Common.Hashing` | CRC-32 of zip entries, vectorized, ported from System.IO.Hashing (third-party notice) | DocSight, PptSight |
| `Archives/` | `Sight.Common.Archives` | Part-name index, zip archive with lookup, file handle stream, and the pool that lends archives to concurrent operations | DocSight, PptSight |
| `Images/` | `Sight.Common.Images` | Verified copy of an image entry (size, CRC-32, cap), part names, media types, destination lookup | DocSight, PptSight |
| `Diagrams/` | `Sight.Common.Diagrams` | SmartArt data part reader: the text of each point, and optionally its id, type and connections, into a sink | DocSight, PptSight |

XLSight links only `CommonThrow.cs` and `Packaging/*.cs` (the glob is not recursive). Put new areas in
their own folder, and never add to `CommonThrow.cs` or `Packaging/`. A hook that a new area needs goes
in its own partial class, such as an `OfficeThrow` partial, that the linking products implement.

The Markdown, Tables and Equations areas came from DocSight. They keep the features that its Word
input needed, as generic Markdown facilities: bookmark anchors and link targets, comment blocks, field
and internal-link flags, and `MD-*` rule ids in comments. A consumer that has no such concept does not
call the matching members. These areas take their inputs through format-neutral types:

- `EmphasisStyle` (bold, italic, strike) is the style of a text run. A product casts its own flags
  to it.
- `ListItemMarker.MaxLevels` is the number of list levels.
- `TableLimits` bounds the memory of a `TableWriter`. `TableWriter` writes a table with one cell as a layout container unless the product
  passes `unwrapLayoutTables: false` (PptSight does).
- `MathNamespace` tells `OmmlLatexWriter` which elements are math.
- `ChartLimits` (rows, series, cell text bytes, and `ChartOptions`) bounds a `ChartBuffer`. `ChartOptions` switch on scatter tables, category levels, number formats (`ChartNumberFormat`), rows by value index, chart-title-only and a count of hidden series; the default is `None`, which keeps the reader as DocSight uses it. PptSight turns all of them on. `IChartXml` is the seam for `ChartReader`: a product wraps its own XML reader, with its namespace classes and its text cleaning, in a struct that implements it. The reader fills the buffer and writes nothing; the product writes the title and the table.
- `DiagramLimits` (items, bytes of one item) and `IDiagramXml` are the seam for `DiagramReader`, like the chart seam. The reader streams the text of each point to an `IDiagramSink`. A sink that returns `WantsStructure` also gets every point with its `modelId` and `type`, and every connection, so that it can build the tree. DocSight does not ask for the structure and writes a flat list.

- `IPooledPackage<TPackage>` is the seam for `ArchivePool<TPackage>`: a product's package type implements it (concurrency message, product exception test, directory check, view over another archive), and the product aliases the closed types (`global using ArchivePool = ...`).
- `ImageThrow` is the seam for `ImageCopy`: each product implements the partial methods that make its own exception, with the `InvalidPackage` kind for a damaged entry or a size or CRC-32 mismatch and the `LimitExceeded` kind for a copy past the cap.

`OutputGate` takes a `NoticeFormatter` that writes its truncation notice. The gate reserves the
formatter's maximum length when it tests whether a unit fits, and a unit carries an integer tag
(`SetUnitTag`) so the notice can name the first unit that a cut dropped. DocSight passes a fixed text.

Rules:

- Namespace `Sight.Common.<Area>`; nothing here is public.
- No format-specific concepts (workbooks, sheets, documents) in the packaging, XML, text and office
  areas. The Markdown areas are the exception described above. Throw through `CommonThrow`, which
  each consumer implements so callers keep their own exception types.
- Only leaf product assemblies (XLSight, DocSight, PptSight) link this folder. Satellite packages such as
  XLSight.Layout already see XLSight's copy through `InternalsVisibleTo`; linking again would
  raise CS0436.
- No project may see the internals of two products, because both copies of a Common type would
  then be visible (CS0433). Grant `InternalsVisibleTo` per product, and give each product its own
  test and benchmark projects.
- Test format-neutral behavior in `tests/Common.Tests`, which compiles this folder directly and
  references no product. Test product wording, such as `CommonThrow` messages, in the product's
  own tests.
