CREATE TABLE folders(id uuid PRIMARY KEY, owner_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE, name text NOT NULL);
ALTER TABLE document_members ADD COLUMN folder_id uuid REFERENCES folders(id) ON DELETE SET NULL;
