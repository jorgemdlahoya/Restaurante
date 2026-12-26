-- Borra los restaurantes que crea la suite completa de Playwright (apps/web/e2e-stack/) y todos sus datos.
--
-- Sólo toca restaurantes cuyo slug empieza por "e2e-". Nunca toca "rinconsitocdmx" ni ningún otro restaurante.
-- Corre dentro de una transacción. Por defecto sólo muestra qué borraría y deshace todo (ROLLBACK).
--
-- Opcional: -v patron=… estrecha la selección (p. ej. -v patron='e2e-limp-%'); por defecto 'e2e-%'.
-- El patrón nunca la amplía fuera del prefijo "e2e-".
--
-- Vista previa (no borra nada):
--   docker compose exec -T db sh -c 'psql -v ON_ERROR_STOP=1 -U "$POSTGRES_USER" -d "$POSTGRES_DB"' < scripts/limpiar_datos_prueba.sql
-- Borrar de verdad:
--   docker compose exec -T db sh -c 'psql -v ON_ERROR_STOP=1 -v accion=COMMIT -U "$POSTGRES_USER" -d "$POSTGRES_DB"' < scripts/limpiar_datos_prueba.sql

\if :{?accion}
\else
  \set accion ROLLBACK
\endif

\if :{?patron}
\else
  \set patron 'e2e-%'
\endif

BEGIN;

CREATE TEMP TABLE r_prueba ON COMMIT DROP AS
  SELECT id FROM restaurantes WHERE slug LIKE 'e2e-%' AND slug LIKE :'patron' AND slug <> 'rinconsitocdmx';

CREATE TEMP TABLE s_prueba ON COMMIT DROP AS
  SELECT id FROM sucursales WHERE restaurante_id IN (SELECT id FROM r_prueba);

\echo 'Restaurantes que se borran:'
SELECT count(*) AS restaurantes_de_prueba FROM r_prueba;
\echo 'Restaurantes que se conservan:'
SELECT nombre, slug FROM restaurantes WHERE id NOT IN (SELECT id FROM r_prueba) ORDER BY nombre;

-- De las tablas hijas a las padres: casi todas las llaves foráneas son RESTRICT.
DELETE FROM trabajos_impresion          WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM consentimientos             WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM envios_codigo               WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM verificaciones_pedido       WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM pedidos                     WHERE restaurante_id IN (SELECT id FROM r_prueba);  -- arrastra sus líneas y opciones
DELETE FROM secuencias_pedido           WHERE sucursal_id    IN (SELECT id FROM s_prueba);
DELETE FROM dispositivos_impresion      WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM platillos_agotados          WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM variantes_agotadas          WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM mensajes_salientes_whatsapp WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM mensajes_entrantes_whatsapp WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM conversaciones_whatsapp     WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM carritos_whatsapp           WHERE restaurante_id IN (SELECT id FROM r_prueba);  -- arrastra sus líneas
DELETE FROM bajas_avisos_whatsapp       WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM cierres_temporales          WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM horarios_sucursal           WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM usuarios_sucursales         WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM grupos_platillo             WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM grupos_variante             WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM opciones_modificador        WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM grupos_modificadores        WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM variantes                   WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM platillos                   WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM categorias                  WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM usuarios                    WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM sucursales                  WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM restaurantes_logo           WHERE restaurante_id IN (SELECT id FROM r_prueba);
DELETE FROM restaurantes                WHERE id             IN (SELECT id FROM r_prueba);

\echo 'Resultado (ROLLBACK = vista previa, nada se borró; COMMIT = borrado):'
\echo :accion
:accion;
