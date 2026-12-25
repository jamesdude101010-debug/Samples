CREATE TABLE filter_views(id uuid PRIMARY KEY, sheet_id uuid NOT NULL REFERENCES sheets(id) ON DELETE CASCADE, user_id uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE, name text NOT NULL, filter jsonb NOT NULL);
CREATE INDEX filter_views_owner ON filter_views(user_id, sheet_id);
