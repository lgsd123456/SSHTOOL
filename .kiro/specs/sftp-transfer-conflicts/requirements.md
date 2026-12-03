# Requirements Document

## Introduction

The SFTP transfer feature (upload and download, including drag-and-drop and recursive folder transfers) currently overwrites any same-named file at the destination without asking, and aborts the entire batch on the first error. This creates two problems: users can silently lose data on the destination, and a single failing item stops an otherwise valid multi-file transfer.

This feature adds interactive conflict resolution and error handling to SFTP transfers. When a destination item with the same name already exists, the user is prompted to choose how to resolve it (replace, skip, rename, or cancel). When a transfer error occurs, the user is prompted whether to skip the failing item, retry it, or abort the batch — the transfer must never freeze on an error. Both conflict and error decisions can be remembered and applied to all subsequent, comparable operations in the same transfer batch, so the user is not repeatedly asked the same question.

The behavior applies uniformly to all transfer entry points: the Upload button, the Download button, and drag-and-drop upload onto the remote pane.

## Requirements

### Requirement 1: Name conflict detection

**User Story:** As a user transferring files, I want the tool to detect when a same-named item already exists at the destination, so that I don't silently overwrite data.

#### Acceptance Criteria

1. WHEN a file is about to be written to the destination AND a file with the same name already exists at that destination path THEN the system SHALL treat this as a name conflict and prompt the user before writing.
2. WHEN a file is about to be written to the destination AND no item with the same name exists there THEN the system SHALL write the file without prompting.
3. WHEN conflict detection queries the destination for existence THEN the system SHALL NOT abort the transfer if the existence check itself fails; it SHALL treat an inconclusive check as "no conflict" and proceed.
4. WHERE the destination is remote (upload) THEN existence SHALL be checked against the remote SFTP path.
5. WHERE the destination is local (download) THEN existence SHALL be checked against the local filesystem path.

### Requirement 2: Conflict resolution choices

**User Story:** As a user facing a name conflict, I want clear options for how to handle it, so that I stay in control of my data.

#### Acceptance Criteria

1. WHEN a name conflict is detected THEN the system SHALL present a dialog offering: Replace, Skip, Rename, and Cancel.
2. WHEN the user chooses Replace THEN the system SHALL overwrite the existing destination item with the source item.
3. WHEN the user chooses Skip THEN the system SHALL leave the existing destination item unchanged and continue with the next item in the batch.
4. WHEN the user chooses Rename THEN the system SHALL write the source item under a new, non-conflicting name at the destination (e.g. by appending a numeric suffix such as `name (1).ext`) without overwriting the existing item.
5. WHEN the user chooses Cancel THEN the system SHALL stop the entire remaining transfer batch.
6. WHEN the conflict dialog is shown THEN it SHALL display enough information to make a decision, including the item name and the destination location.

### Requirement 3: Remembering conflict decisions for the batch

**User Story:** As a user transferring many files, I want to apply my choice to all remaining conflicts, so that I am not asked the same question repeatedly.

#### Acceptance Criteria

1. WHEN the conflict dialog is shown THEN it SHALL include an "Apply to all remaining conflicts" option (e.g. a checkbox).
2. WHEN the user selects "Apply to all remaining conflicts" AND chooses Replace, Skip, or Rename THEN the system SHALL apply that same resolution automatically to every subsequent name conflict in the current transfer batch without prompting again.
3. WHILE a remembered conflict resolution is active THE system SHALL NOT display the conflict dialog for subsequent conflicts in the same batch.
4. WHEN a new transfer batch is started (a new Upload, Download, or drag-drop action) THEN any remembered conflict resolution from a previous batch SHALL NOT carry over; the new batch SHALL start with no remembered decision.
5. IF the user chooses Cancel THEN the "Apply to all" state SHALL be irrelevant because the batch stops.

### Requirement 4: Transfer error handling

**User Story:** As a user, I want a failing item to not freeze or silently kill my whole transfer, so that I can continue transferring the rest.

#### Acceptance Criteria

1. WHEN an error occurs while transferring an individual item (e.g. permission denied, connection hiccup, unreadable source) THEN the system SHALL catch the error and prompt the user rather than aborting the whole batch or freezing the UI.
2. WHEN a transfer error prompt is shown THEN it SHALL offer: Retry, Skip, and Abort.
3. WHEN the user chooses Retry THEN the system SHALL attempt the same item again.
4. WHEN the user chooses Skip THEN the system SHALL move on to the next item in the batch, leaving the failed item incomplete.
5. WHEN the user chooses Abort THEN the system SHALL stop the entire remaining transfer batch.
6. WHEN the transfer error prompt is shown THEN it SHALL display the failing item name and the error message.
7. IF a partially-written destination file resulted from the error THEN the system SHOULD clean up or clearly leave it consistent so a later Retry or Skip does not corrupt state.

### Requirement 5: Remembering error decisions for the batch

**User Story:** As a user, I want to apply my error choice to all remaining errors, so that I am not repeatedly interrupted when many items fail the same way.

#### Acceptance Criteria

1. WHEN the transfer error prompt is shown THEN it SHALL include an "Apply to all remaining errors" option (e.g. a checkbox).
2. WHEN the user selects "Apply to all remaining errors" AND chooses Skip THEN the system SHALL automatically skip every subsequent erroring item in the current batch without prompting again.
3. WHEN the user selects "Apply to all remaining errors" AND chooses Abort THEN the system SHALL stop the batch (equivalent to a single Abort).
4. WHERE the user selects "Apply to all remaining errors" with Retry THEN the system MAY apply a single automatic retry per subsequent error and, if that retry also fails, fall back to prompting again (Retry is not remembered as an infinite silent loop).
5. WHEN a new transfer batch is started THEN any remembered error resolution SHALL NOT carry over from a previous batch.

### Requirement 6: Consistent application across transfer entry points

**User Story:** As a user, I want conflict and error handling to work the same whether I upload, download, or drag-and-drop, so that behavior is predictable.

#### Acceptance Criteria

1. WHEN the user transfers via the Upload button THEN conflict and error handling SHALL apply as specified.
2. WHEN the user transfers via the Download button THEN conflict and error handling SHALL apply as specified.
3. WHEN the user transfers via drag-and-drop onto the remote pane THEN conflict and error handling SHALL apply as specified.
4. WHERE a transfer includes folders expanded recursively into many files THEN conflict and error handling SHALL apply per individual file within the expanded set, and remembered decisions SHALL apply across the whole expanded set.

### Requirement 7: UI responsiveness and cancellation

**User Story:** As a user, I want the transfer window to stay responsive and cancellable while prompts appear, so that I never get a frozen application.

#### Acceptance Criteria

1. WHILE a conflict or error prompt is awaiting user input THE underlying transfer worker SHALL wait for the decision without blocking or freezing the main UI thread.
2. WHEN a prompt is dismissed with a decision THEN the transfer SHALL resume according to that decision.
3. WHEN the user cancels via the existing transfer window Cancel control THEN the batch SHALL stop at the next safe point regardless of pending or remembered decisions.
4. WHEN the batch completes, is skipped through, or is aborted THEN the transfer window SHALL close or report completion, and the affected pane (remote for upload, local for download) SHALL refresh to reflect the final state.
