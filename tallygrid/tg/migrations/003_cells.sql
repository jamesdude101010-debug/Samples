DROP TABLE cells;
CREATE TABLE cells(sheet_id uuid NOT NULL REFERENCES sheets ON DELETE CASCADE, row_id text NOT NULL, col_id text NOT NULL, input text NOT NULL DEFAULT '', style jsonb NOT NULL DEFAULT '{}', revision bigint NOT NULL, actor_id uuid, PRIMARY KEY(sheet_id,row_id,col_id));
