ALTER TABLE sheets ADD COLUMN layout jsonb NOT NULL DEFAULT '{"rows":{"runs":[[0,100000]],"next":100000},"cols":{"runs":[[0,26]],"next":26}}';
ALTER TABLE sheets ADD COLUMN deleted boolean NOT NULL DEFAULT false;
