# OpenBRUTAL visual identity

![OpenBRUTAL Horizon banner](banner.png)

Use the [vector mark](mark.svg) for compact placements and the full banner for a project header. Leave clear space around the mark equal to one orange bar height. Preserve the proportions and the mixed-case spelling **OpenBRUTAL**.

| Color | Hex | Role |
| --- | --- | --- |
| Midnight | `#081321` | Banner background |
| Ember | `#FF5824` | Mark on midnight |
| Glacier | `#79E6D9` | Technical labels |
| Snow | `#F5F7F9` | Wordmark |

## Reproduce Horizon

Follow the [render instructions](../../README.md#render-the-repository-banner). The [script](../../samples/scripts/horizon.obr) controls elevation, the [engine sample](../../samples/OpenBrutal.Playground/Horizon.cs) builds ordered contours and the [SVG template](../../samples/OpenBrutal.Playground/horizon.svg) supplies the mark, type, sky and sun.

The repository PNG is a 1440 × 420 browser capture of the generated SVG at unit pixel scale. Use the PNG for consistent type across browsers. SVG text uses the local Arial, Helvetica or sans-serif fallback. CI compares the SVG bytes across worker counts on each host.
