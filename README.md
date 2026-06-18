# Sediments Interface — Geomorphology Table

Kinect-powered physical terrain scanner with MongoDB point cloud storage and OpenGL visualization.

## Stack
- **C# .NET Framework 4.x** — Windows Forms application
- **Kinect v2** — depth sensor for 3D terrain scanning
- **MongoDB 2.2.4** — point cloud storage engine
- **OpenTK 1.1** — real-time 3D rendering
- **Rhino3dmIO 5.1** — geometry export to Rhino

## Architecture
- `Database` — MongoDB client managing `depthData.depthFrames` and `depthData.recordings`
- `PlayBackPanel` — WinForms UI with frame slider, recording selector, export/delete
- `UI` — static helper for global state

## Data Model
Each frame stores an array of `{frame, x, y, z, timestamp, name, tag}` BSON documents.

## Source
- `src/SedimentsInterface.cs` — reconstructed from IL disassembly (2025-06)
- Original compiled `.exe` and DLLs — extracted from pinus NAS lab_cleanup archive
- Original C# source files are lost — this reconstruction is the best available copy

## Recovered from
`pinus/00_archive/projects_archive/lab_cleanup/Sediments Interface/Release/`
