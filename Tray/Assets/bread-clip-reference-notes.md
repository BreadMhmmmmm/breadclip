# Clips icon — supplied bread clip

Input: user attachment `codex-clipboard-c140ca0e-6838-4a9c-b9c6-ca5f4717e410.png`.
Original retained in `gameplay-validation/20261031-067-icon-storage-status/source-reference.png`.

Output: `Tray/Assets/bread-clip-reference.png`, an RGBA PNG with a transparent
exterior and central cutout. Native rendering fits its alpha bounds to the
existing icon grid, preserving proportions and using grey for inactive states.

Tool: built-in `image_gen.imagegen`, edit mode, `transparent_background: true`.
The generated original is retained under the Codex generated-images directory;
the project copy is embedded in the portable application. No API/CLI fallback.

Exact prompt:

> Use case: background-extraction. Edit the attached image only. Remove the white/off-white background completely, including the white negative-space cutout connected to the left side. Preserve the exact toast-brown bread bag clip silhouette, orientation, contour, rounded lobes, warm colour, subtle texture and proportions. Do not redesign, add objects, text, shadows, highlights, outlines or change the icon. Produce a clean high-resolution RGBA PNG on a genuinely transparent background, tightly framed with small even transparent padding, suitable for a Windows app navigation icon.
