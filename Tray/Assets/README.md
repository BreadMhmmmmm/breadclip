# Current app mascot — user's Codex pet

`bread-clip-reference.png` is a separate, user-supplied Clips-navigation mark
with its white background removed using built-in imagegen. See
`bread-clip-reference-notes.md` for the exact edit prompt and provenance. Its
transparent exterior/cutout are preserved; selection colours are applied only
when rendering. It does not replace the Codex-pet mascot used in app branding.

The app uses the user's existing cloud pet artwork, retrieved through the Pets plugin. Stable pet ID: `pet_6abc49b4766481919cda5d235ea52b96`. No new illustration or image-generation prompt was used for this replacement.

- `codex-pet-spritesheet-source.png`: original transparent v2 sprite sheet,1536×2288. Build114 verified it byte-for-byte against a fresh authenticated download of the current pet. SHA256:F97CB44B805786583EF6E4D4788C3BA2EB7108242F768B61B84026F103A8C169. Signed download URLs are not persisted. The splash embeds this original and crops its first idle frame directly.
- `bread-mascot.png`: 32×32 transparent static mark extracted from the original idle frame at row 0, column 0 (192×208 cell). Alpha bounds were cropped and scaled with nearest-neighbour sampling into a 28 px box with transparent padding.
- `bread-mascot.ico`: the same sprite packaged at native Windows icon sizes for caption/executable branding.

The native caption/app icon keeps the small32×32 mark. The splash no longer enlarges that reduced icon: it uses the original idle, smiling-blink and waving frames with a common(5,8,182,190) cell crop, preserving their proportions at128×134 with nearest-neighbour rendering. Waving frames are aligned to the same feet baseline; the rise stops at the body/rim line. The source sheet is embedded for exact artwork provenance, decoded once and disposed after producing the small cached sprite. No pet regeneration, repainting or change to the user’s selected Codex pet occurs.

The earlier generated toast is superseded. Its original source and generation notes remain in `bread-mascot-source.png` and `bread-mascot-generated-notes.md` as project history, not active runtime assets.
