# R-0017 — File uploads and storage

- **Status:** agreed
- **Owner:** Project owner
- **Related:** R-0006, R-0010, R-0012, R-0019

## Problem

Receipts, invoices and meeting minutes are evidence for financial records. They contain personal data and may be malicious files. Source: planning interview, 2026-12-11.

## Goal

Uploaded evidence is safe to store and serve, visible only to those allowed to see its record, and never lost.

## Functional requirements

- **FR-1:** Uploads must be limited to JPEG, PNG, WebP and PDF, checked by file signature, not extension. A stored file or picture must be at most 512 KB, unless the administrator sets another limit for the building, from 100 KB to 5 MB. A changed limit applies to new files only.
- **FR-2:** Images must be re-encoded and stripped of metadata (EXIF, GPS) before storage; the original is not kept.
- **FR-3:** Files must be stored on a mounted volume or S3-compatible storage, chosen by configuration, under random keys.
- **FR-4:** A file must be served only after checking access to the record that owns it, with `Content-Disposition: attachment` for PDFs and `X-Content-Type-Options: nosniff`.
- **FR-5:** Files linked to financial records must never be deleted.
- **FR-6 (after release 1.0):** Optional ClamAV scanning, off by default, must scan each upload before it becomes visible.

## Acceptance criteria

- **AC-1 (FR-1):** Given a `.jpg` file that is really an HTML document, when uploaded, then it is refused with `files.type_not_allowed`.
- **AC-2 (FR-2):** Given a phone photo with GPS metadata, when uploaded and downloaded, then the downloaded file has no EXIF data.
- **AC-3 (FR-4):** Given a resident of apartment 5, when they request a receipt belonging to apartment 8's claim, then the response is 404.
- **AC-4 (FR-1):** Given a building without a limit of its own, when a record is saved with a file of more than 512 KB, then it is refused with `files.too_large`; after the administrator raises the building's limit above the file's size, it is accepted.

## Non-functional requirements

- **NFR-1 (security):** ASVS 5.0 level 2 file handling requirements (V5).

## Constraints

- No FTP storage. No image content in the database (DATA-05).

## Assumptions

- None.

## Out of scope

- File versioning.

## Open questions

- None.

## Revision history

| Date | Change | Reason | Agreed by |
| --- | --- | --- | --- |
| 2026-12-11 | Created | Planning interview | Project owner |
| 2026-12-11 | Status agreed | Implementation plan accepted | Project owner |
| 2026-12-21 | Proposed with step 2.3, for the owner's review: pictures over 25 megapixels are refused; a file is uploaded before its record and deleted after 24 hours when no record took it, with at most 20 such uploads per user; the ClamAV scan status joins with FR-6 in M7 | Choices made while building step 2.3 | — |
| 2026-12-22 | FR-1: 512 KB per stored file and picture by default, and the administrator may set another limit for a building, 100 KB to 5 MB; AC-4 added. The browser makes a picture over the limit smaller before the upload | Owner's review of step 2.5 | Project owner, 2026-12-22 |
| 2026-12-23 | FR-6 moved from M7 to after release 1.0; uploads are not scanned for viruses until then (risk K32) | Owner: postpone what release 1.0 does not need | Project owner, 2026-12-23 |
