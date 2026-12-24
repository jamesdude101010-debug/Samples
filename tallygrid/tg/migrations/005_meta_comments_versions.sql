ALTER TABLE sheets ADD COLUMN meta jsonb NOT NULL DEFAULT '{}';
ALTER TABLE documents ADD COLUMN meta jsonb NOT NULL DEFAULT '{}';
CREATE TABLE comments(id uuid PRIMARY KEY, document_id uuid NOT NULL REFERENCES documents ON DELETE CASCADE, sheet_id uuid NOT NULL REFERENCES sheets ON DELETE CASCADE, row_id text NOT NULL, col_id text NOT NULL, parent_id uuid REFERENCES comments ON DELETE CASCADE, author_id uuid REFERENCES users ON DELETE SET NULL, body text NOT NULL, resolved boolean NOT NULL DEFAULT false, created_at timestamptz NOT NULL DEFAULT now(), updated_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX comment_doc ON comments(document_id);
CREATE TABLE notifications(id uuid PRIMARY KEY, user_id uuid NOT NULL REFERENCES users ON DELETE CASCADE, document_id uuid NOT NULL REFERENCES documents ON DELETE CASCADE, comment_id uuid REFERENCES comments ON DELETE CASCADE, text text NOT NULL, read boolean NOT NULL DEFAULT false, created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX notification_user ON notifications(user_id);
CREATE TABLE versions(id uuid PRIMARY KEY, document_id uuid NOT NULL REFERENCES documents ON DELETE CASCADE, revision bigint NOT NULL, name text, author_id uuid REFERENCES users ON DELETE SET NULL, data jsonb NOT NULL, created_at timestamptz NOT NULL DEFAULT now());
CREATE INDEX version_doc ON versions(document_id,created_at);
