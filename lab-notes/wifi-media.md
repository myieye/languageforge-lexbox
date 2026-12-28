# Media over Wi-Fi (claude/media-over-wifi, on #262)
## Design
- After each text sync that worked, the joiner copies media in the background, one file at a time, pulls first (a good copy replaces a damaged one here before it is offered), then pushes. The next text sync doesn't wait for it, and only one copy runs at a time.
- `HttpMediaStore : IMediaStore` on the joiner; the existing `MediaCopier` drives it. Routes on the server that's already there, behind the same token check and with the project id:
  GET media/{project} (id -> length), GET media/{project}/{id} (name, length, SHA-256), GET .../{id}/piece?offset, PUT media/{project}/{id}?name&length&sha256&offset (empty body = "what do you have?").
- Pieces of 256 KB, so memory is bounded, each piece checks the token again, and a cut costs one piece.
- Resume: what arrived stays in `.partial-wifi-<id>-<length>-<hash>` in the project's media folder. Other content has another name. Whole file is hashed before `AddLocalCopy` (temp file, length check, move). Leftovers go after 7 days.
- Old host: 404 on the list = nothing to do, no message. Old joiner never asks. Nothing permanent: routes only, no stored format.
- Screen: one count line + one warning line in the joined panel (ux-expert). No switch, no prompt.
## What could break -> see the risk table in the PR
