# Security Policy

## Reporting a vulnerability

Please do not include sensitive vulnerability details in public issues or discussions.

The public [GitHub Security Advisories page](https://github.com/sandrogiacom/duplicate-file-finder/security/advisories) was checked on 2026-12-27. It shows no published advisories, and its public view does not confirm whether private vulnerability reporting is enabled. Therefore, private reporting through GitHub is not confirmed as available. A maintainer must verify that the feature is enabled and update this policy before it is presented as a reporting channel. Until then, no private reporting channel is confirmed for this project. No supported versions or response-time commitments are stated.

## Privacy and data handling

Duplicate File Finder processes the files and folders you select on your PC. The application itself does not upload file names or contents.

Similar Videos runs `ffmpeg.exe` and `ffprobe.exe` from the configured folder or `PATH`. Use copies obtained from sources you trust, and consider the local media files you select when using external tools.

## File removal and data recovery

Review selected files before removal. The app requires explicit confirmation for every individual and batch removal, regardless of saved settings; canceling leaves the files, results and selection unchanged. Moving files to the Windows Recycle Bin is recoverable when supported, but the Recycle Bin is unavailable on some network or removable drives.

Permanent deletion removes the file directly without overwriting its contents or sending it to the Recycle Bin. This cannot be undone by the app and does not guarantee secure erasure: SSD wear leveling, cloud-synced folders, version history, journaling file systems and network shares may retain data or copies. Keep backups of files you may need; use encryption for data that must be unrecoverable.