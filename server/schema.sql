CREATE TABLE IF NOT EXISTS runs (
  id TEXT PRIMARY KEY,
  nick TEXT NOT NULL,
  nick_key TEXT NOT NULL,
  amount INTEGER NOT NULL,
  day TEXT NOT NULL,
  time INTEGER NOT NULL,
  created INTEGER NOT NULL,
  message_id TEXT
);
CREATE INDEX IF NOT EXISTS runs_by_day ON runs (day, nick_key);
CREATE TABLE IF NOT EXISTS summaries (day TEXT PRIMARY KEY);
