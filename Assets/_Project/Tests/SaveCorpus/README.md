# Corpus de compatibilidad de partidas (0.0.93)

Partidas reales escritas por versiones publicadas de RETAGUARDIA, comprimidas en GZip. Cada versión en curso debe
cargarlas todas sin perder ni alterar un solo campo, con el legado de la campaña (doctrina codificada, árbol permanente,
cuadro de veteranos, condecoraciones, méritos) intacto y con una recarga que dé la misma huella de estado.

## Origen

Cada archivo procede de la batería sin cabeza de la versión que indica su nombre, ejecutada sobre el árbol publicado de
esa versión con un gancho de volcado: una instantánea cada tres días de campaña y otra al cerrar cada escenario. De las
797 instantáneas obtenidas (17 versiones, de 0.0.4 a 0.0.91) se conservan hasta tres por versión:

- `_a`: la instantánea más avanzada (más ciclos de campaña).
- `_b`: la de más expedientes de doctrina codificados.
- `_c`: la de más repliegues, rangos del árbol y veteranos del cuadro.

## Nombre

`v<mayor>_<menor>_<parche>_<letra>.bytes`. La extensión `.bytes` hace que Unity lo importe como recurso de texto binario
sin tocar el contenido.

## Uso

- `Retaguardia.SaveSystem.SaveCorpus` localiza y descomprime el corpus.
- `SaveCorpusTests` (EditMode) y el escenario sin cabeza `Persistence` lo recorren con la auditoría de carga
  (`SaveAudit`).

Al publicar una versión que cambie el formato de algún registro, añada aquí partidas de la versión anterior antes de
publicar la migración.
