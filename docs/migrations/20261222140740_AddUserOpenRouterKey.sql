-- Migration 20261222140740_AddUserOpenRouterKey (change add-account-panel-and-ai-availability)
-- Adds two nullable columns to users for the OpenRouter key a user can save on the Account page:
-- the key encrypted by the application, and its last four characters for showing it shortened.
-- Existing users get NULL in both, so nobody has a personal key and AI generation keeps using the
-- application's key.
--
-- Safe to run more than once. Run it BEFORE deploying the new application version:
-- the application does not apply migrations itself.
--
-- Rollback (every saved personal key is lost; users fall back to the application's key):
--   ALTER TABLE users DROP COLUMN IF EXISTS "OpenRouterKeyEncrypted", DROP COLUMN IF EXISTS "OpenRouterKeyLastFour";
--   DELETE FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222140740_AddUserOpenRouterKey';

START TRANSACTION;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222140740_AddUserOpenRouterKey') THEN
    ALTER TABLE users ADD "OpenRouterKeyEncrypted" text;
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222140740_AddUserOpenRouterKey') THEN
    ALTER TABLE users ADD "OpenRouterKeyLastFour" character varying(4);
    END IF;
END $EF$;

DO $EF$
BEGIN
    IF NOT EXISTS(SELECT 1 FROM "__EFMigrationsHistory" WHERE "MigrationId" = '20261222140740_AddUserOpenRouterKey') THEN
    INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
    VALUES ('20261222140740_AddUserOpenRouterKey', '10.0.15');
    END IF;
END $EF$;
COMMIT;

