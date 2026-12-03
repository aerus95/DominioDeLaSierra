-- Actualización de catálogo del 03/12/2026.
-- Reproduce en otra base el estado final aplicado en local:
--   los productos de tipo Wine pasan a Standard;
--   Tinto y Blanco existen como categorías raíz;
--   los productos de Agua y de la categoría comercial Vinos se reparten entre ellas;
--   Agua y Vinos desaparecen.
--
-- No es una migración de esquema. No elimina productos, pedidos, facturas,
-- precios, imágenes, stock ni reservas. No modifica OrderItems.
-- Es idempotente: una segunda ejecución no vuelve a mover datos ya corregidos.
-- Ejecutar solo durante un despliegue autorizado. No lanzarlo contra producción
-- hasta entonces.

BEGIN;

DO $$
BEGIN
  IF (SELECT COUNT(*) FROM "Categories" WHERE "Name" = 'Agua') > 1 THEN
    RAISE EXCEPTION 'hay más de una categoría Agua';
  END IF;
  IF (SELECT COUNT(*) FROM "Categories" WHERE "Name" = 'Vinos') > 1 THEN
    RAISE EXCEPTION 'hay más de una categoría Vinos';
  END IF;
  IF EXISTS (SELECT 1 FROM "Categories" WHERE "Slug" = 'tinto' AND "Name" <> 'Tinto') THEN
    RAISE EXCEPTION 'el slug tinto pertenece a otra categoría';
  END IF;
  IF EXISTS (SELECT 1 FROM "Categories" WHERE "Name" = 'Tinto' AND "Slug" <> 'tinto') THEN
    RAISE EXCEPTION 'Tinto ya existe con otro slug';
  END IF;
  IF EXISTS (SELECT 1 FROM "Categories" WHERE "Slug" = 'blanco' AND "Name" <> 'Blanco') THEN
    RAISE EXCEPTION 'el slug blanco pertenece a otra categoría';
  END IF;
  IF EXISTS (SELECT 1 FROM "Categories" WHERE "Name" = 'Blanco' AND "Slug" <> 'blanco') THEN
    RAISE EXCEPTION 'Blanco ya existe con otro slug';
  END IF;
  IF EXISTS (
    SELECT 1
    FROM "Categories" AS child
    JOIN "Categories" AS parent ON parent."Id" = child."ParentCategoryId"
    WHERE parent."Name" IN ('Agua', 'Vinos')
      AND child."Slug" NOT IN ('tinto', 'blanco')
  ) THEN
    RAISE EXCEPTION 'Agua o Vinos tienen una categoría hija distinta de Tinto y Blanco';
  END IF;
END $$;

CREATE TEMP TABLE catalog_guard ON COMMIT DROP AS
SELECT
  (SELECT COUNT(*) FROM "Products") AS products,
  (SELECT COALESCE(SUM("Price"), 0) FROM "Products") AS price_sum,
  (SELECT COUNT(*) FROM "Orders") AS orders,
  (SELECT COUNT(*) FROM "OrderItems") AS order_items,
  (SELECT COUNT(*) FROM "OrderItems" WHERE "Kind" = 'Wine') AS historical_wine_items,
  (SELECT COUNT(*) FROM "Invoices") AS invoices;

INSERT INTO "Categories" ("Id", "Name", "Slug", "ParentCategoryId", "Active")
SELECT gen_random_uuid(), 'Tinto', 'tinto', NULL, TRUE
WHERE NOT EXISTS (SELECT 1 FROM "Categories" WHERE "Slug" = 'tinto');

INSERT INTO "Categories" ("Id", "Name", "Slug", "ParentCategoryId", "Active")
SELECT gen_random_uuid(), 'Blanco', 'blanco', NULL, TRUE
WHERE NOT EXISTS (SELECT 1 FROM "Categories" WHERE "Slug" = 'blanco');

WITH retiring AS (
  SELECT "Id"
  FROM "Categories"
  WHERE "Name" IN ('Agua', 'Vinos')
),
ranked AS (
  SELECT
    product."Id",
    row_number() OVER (ORDER BY product."Id") AS n,
    count(*) OVER () AS total
  FROM "Products" AS product
  JOIN retiring ON retiring."Id" = product."CategoryId"
)
UPDATE "Products" AS product
SET
  "CategoryId" = CASE
    WHEN ranked.n <= (ranked.total + 1) / 2
      THEN (SELECT "Id" FROM "Categories" WHERE "Slug" = 'tinto')
    ELSE (SELECT "Id" FROM "Categories" WHERE "Slug" = 'blanco')
  END,
  "UpdatedAt" = CURRENT_TIMESTAMP
FROM ranked
WHERE product."Id" = ranked."Id"
  AND product."CategoryId" IS DISTINCT FROM CASE
    WHEN ranked.n <= (ranked.total + 1) / 2
      THEN (SELECT "Id" FROM "Categories" WHERE "Slug" = 'tinto')
    ELSE (SELECT "Id" FROM "Categories" WHERE "Slug" = 'blanco')
  END;

UPDATE "Products"
SET "Kind" = 'Standard', "UpdatedAt" = CURRENT_TIMESTAMP
WHERE "Kind" = 'Wine';

UPDATE "Categories" AS child
SET "ParentCategoryId" = NULL
WHERE child."ParentCategoryId" IN (
  SELECT "Id" FROM "Categories" WHERE "Name" IN ('Agua', 'Vinos')
);

DELETE FROM "Categories" AS retiring
WHERE retiring."Name" IN ('Agua', 'Vinos')
  AND NOT EXISTS (SELECT 1 FROM "Products" AS product WHERE product."CategoryId" = retiring."Id")
  AND NOT EXISTS (SELECT 1 FROM "Categories" AS child WHERE child."ParentCategoryId" = retiring."Id");

DO $$
DECLARE
  guard catalog_guard%ROWTYPE;
BEGIN
  SELECT * INTO guard FROM catalog_guard;

  IF (SELECT COUNT(*) FROM "Products") <> guard.products THEN
    RAISE EXCEPTION 'el número de productos ha cambiado';
  END IF;
  IF (SELECT COALESCE(SUM("Price"), 0) FROM "Products") <> guard.price_sum THEN
    RAISE EXCEPTION 'los precios han cambiado';
  END IF;
  IF (SELECT COUNT(*) FROM "Orders") <> guard.orders
     OR (SELECT COUNT(*) FROM "OrderItems") <> guard.order_items
     OR (SELECT COUNT(*) FROM "OrderItems" WHERE "Kind" = 'Wine') <> guard.historical_wine_items
     OR (SELECT COUNT(*) FROM "Invoices") <> guard.invoices THEN
    RAISE EXCEPTION 'los pedidos o las facturas han cambiado';
  END IF;
  IF NOT EXISTS (SELECT 1 FROM "Categories" WHERE "Name" = 'Tinto' AND "Slug" = 'tinto' AND "ParentCategoryId" IS NULL)
     OR NOT EXISTS (SELECT 1 FROM "Categories" WHERE "Name" = 'Blanco' AND "Slug" = 'blanco' AND "ParentCategoryId" IS NULL) THEN
    RAISE EXCEPTION 'Tinto o Blanco no han quedado como categorías raíz';
  END IF;
  IF EXISTS (SELECT 1 FROM "Categories" WHERE "Name" IN ('Agua', 'Vinos')) THEN
    RAISE EXCEPTION 'Agua o Vinos siguen existiendo';
  END IF;
  IF EXISTS (SELECT 1 FROM "Products" WHERE "Kind" = 'Wine') THEN
    RAISE EXCEPTION 'siguen productos con tipología Wine';
  END IF;
END $$;

COMMIT;
