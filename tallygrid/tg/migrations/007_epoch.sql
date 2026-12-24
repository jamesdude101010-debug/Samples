-- Changes on every backup restore, so edits queued before it are not replayed. Never backed up.
CREATE TABLE server_state(epoch text NOT NULL);
INSERT INTO server_state VALUES('');
