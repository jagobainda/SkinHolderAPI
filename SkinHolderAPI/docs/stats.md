# API de estadísticas

Las 10 rutas bajo `/stats` son GET y requieren autenticación. La API toma el usuario del claim `sub`. Los registros y los precios se consultan dentro de ese usuario. Un registro solicitado por ID que no existe o pertenece a otro usuario devuelve `404` con el código `registro_not_found`. Una consulta inválida devuelve `400` con `ValidationProblemDetails` y el código `validation_failed`. Las consultas válidas sin datos devuelven `200` con colecciones vacías, métricas nulas y conteos de cero según corresponda.

## Parámetros

| Parámetro | Valores y comportamiento |
| --- | --- |
| `market` | `steam`, `csfloat`, `buff` o `all`. Por defecto `all`, con las claves `steam`, `csfloat` y `buff` en ese orden. Al seleccionar un mercado, el mapa contiene solo su clave. |
| `from`, `to` | Fechas exactas `yyyy-MM-dd` en Madrid desde `1900-01-01`, ambas inclusive. Con solo `from`, el final es hoy en Madrid. Con solo `to`, el inicio es el primer registro del usuario. Si el corte precede al primer registro o el usuario carece de histórico, se devuelve una respuesta vacía. Si el rango explícito o inferido supera cinco años de calendario, se devuelve `400`. Si se omiten los dos parámetros, se consulta todo el histórico. |
| `page`, `pageSize` | Página desde 1 y tamaño entre 1 y 100. Por defecto 1 y 50. |
| `period`, `limit` | Para movers, `1d`, `7d`, `30d`, `90d` o `1y` y un máximo por ranking entre 1 y 100. Por defecto `7d` y 10. |
| `registroId`, `compareTo`, `itemId` | Identificadores positivos. `compareTo` admite cualquier otro registro propio. `itemId` identifica un artículo del catálogo. |

## Catálogo

| Endpoint | Parámetros | Estadísticas |
| --- | --- | --- |
| `/stats/summary` | `market`, `from`, `to` | Último valor bruto guardado por mercado, mejores mercados por valor, invertido actual, P/L de las posiciones actuales, ítems distintos, unidades, número de registros y último registro del rango. Incluye cambios a 7 días, 30 días y un año (`changes.7d`, `changes.30d` y `changes.1y`) y el drawdown actual desde el máximo del rango. |
| `/stats/evolution` | `market`, `from`, `to` | Serie de totales guardados. Cada punto añade `invested` con la inversión del registro. `investedLine` conserva la inversión actual como referencia. |
| `/stats/attribution` | `registroId`, `compareTo`, `market` | Compara el registro indicado con el anterior o con `compareTo` y devuelve el registro base en `baseline`. Clasifica los ítems por presencia en los registros y calcula las contribuciones que tienen dos precios comparables. Incluye cambio total y residuo por mercado. Sin anterior devuelve comparación e impactos vacíos. |
| `/stats/items` | `market`, `from`, `to`, `page`, `pageSize` | Posiciones actuales ordenadas por identificador con cantidad, precio medio de compra, invertido, último precio y valor guardado para ese ítem, P/L bruto, variación de valor a 7 y 30 días y precio unitario de equilibrio tras comisión. |
| `/stats/items/{itemId}/history` | `market`, `from`, `to` | Precio unitario y valor calculado con la cantidad de cada registro del ítem. `quantity` en la raíz es la cantidad actual. Un ítem sin posición ni observaciones propias en el rango produce nombre nulo e histórico vacío. |
| `/stats/movers` | `market`, `period`, `limit` | Subidas y bajadas por porcentaje de precio unitario, con la cantidad del último registro y el cambio absoluto de valor entre los dos registros. Requiere precio en ambas fechas. |
| `/stats/composition` | `market`, `from`, `to` | Ítems distintos, unidades y valor del último registro del rango por tipo, desgaste, StatTrak™, Souvenir y arma. Concentración top 1/5/10, HHI y curva de Pareto. |
| `/stats/activity` | `from`, `to` | Conteos por mes y por día con registros para el heatmap, intervalo medio y mayor hueco con fechas. `sessions` incluye los inicios de sesión por cliente, dispositivo y mes. |
| `/stats/registros` | `market`, `from`, `to`, `page`, `pageSize` | Registros paginados del más reciente al más antiguo, totales por mercado y variación frente al anterior real, aunque el anterior quede fuera de la página o del rango. |
| `/stats/registros/{registroId}` | `market` | Totales guardados y desglose por ítem con nombre, cantidad del registro, precio unitario y valor. |

## Fechas y cálculos

- `registros.fechahora` es la hora de pared guardada en Europe/Madrid. La API devuelve fechas ISO 8601 con offset de Madrid mediante `SpainTime.ToOffset`. Empata por ID y agrupa por calendario local. La actividad mide el tiempo transcurrido entre instantes con offset. Las horas repetidas durante el cambio de otoño quedan sujetas al offset que asigna `SpainTime` al valor guardado.
- Elige el último registro del rango como referencia actual. Las comparaciones de 1, 7, 30 y 90 días o un año restan el periodo de la fecha y hora de ese registro en el calendario de Madrid y buscan el último registro del rango en esa fecha y hora o antes. Un año equivale a un año de calendario. `items` devuelve el ID y la fecha base en `baselines.<periodo>` y `movers` en `baseline`. `summary` solo devuelve el cambio por mercado en `changes.<periodo>.markets`. Si falta un registro base, la referencia y el cambio quedan nulos. Si existe la base pero falta un precio o total necesario, se devuelve la referencia y el cambio de ese mercado queda nulo.
- Un precio o total de mercado ausente es `null`. La API conserva el registro y deja ese valor nulo. Los faltantes quedan fuera de máximos, comparaciones y rankings.
- `change.absolute` es valor final menos valor inicial. Los porcentajes se expresan en puntos porcentuales y son nulos si la base es cero. En `movers`, el porcentaje mide la variación del precio unitario y el importe absoluto recoge también las diferencias de cantidad. El HHI es la suma de cuadrados de las cuotas en escala 0–1. Pareto empieza en (0, 0) y considera los ítems con valor disponible en orden descendente. Los importes se expresan en EUR.
- Cada `itemprecio` conserva la cantidad y el precio medio de compra del ítem al crear el registro. El valor por ítem multiplica el precio unitario por esa cantidad. La composición cuenta todas las filas guardadas y calcula cuotas con el valor disponible por mercado. Un grupo sin precios devuelve valor nulo.
- `summary.invested` y `evolution.investedLine` suman cantidad × precio medio de compra de las posiciones actuales. Cada `evolution.points[].invested` suma `round(cantidad × preciomediocompra, 2)` de las filas del registro con coste disponible. Los tres importes son nulos cuando ninguna fila aplicable tiene coste. Un coste guardado igual a cero sí contribuye a la suma.
- En `items`, `averagePurchasePrice` e `invested` describen la posición actual y son nulos si falta el coste. El P/L de `summary` y `items` compara el coste actual con la valoración de la misma cantidad actual al último precio guardado. Para cada mercado solo participan las posiciones con ese precio y con coste conocido. Si ninguna cumple ambas condiciones, el P/L es nulo. El equilibrio también es nulo si falta el coste.
- El drawdown de `summary` compara el último valor con el máximo observado en el rango. El porcentaje es negativo por debajo del pico.
- En atribución, la contribución es la diferencia entre las dos valoraciones guardadas y su cuota usa el cambio del total como denominador. `quantity` muestra la cantidad del registro final, o la del registro base para `disappeared`. Los ítems `new`, `disappeared` y los que tienen un precio ausente en cualquiera de los dos registros devuelven contribución nula. `estimatedContributions` suma las contribuciones calculadas. El residuo resta esa suma al cambio del total y recoge el efecto de las observaciones sin contribución.
- El parser infiere el tipo desde el market hash name de Steam guardado en `items.markethashname`. Los tipos son `knife`, `gloves`, `weaponSkin`, `sticker`, `container`, `capsule`, `agent`, `patch`, `graffiti`, `musicKit`, `charm` y `other`. Reconoce cápsulas históricas de Majors por año y sufijo `Legends`, `Challengers`, `Returning Challengers`, `Minor Challengers` o `Contenders`, con variante opcional `(Holo/Foil)` o `(Foil)`. El desgaste se agrupa en `FN`, `MW`, `FT`, `WW`, `BS` o `none`. En StatTrak™ y Souvenir los grupos son `true` y `false`. El grupo de arma usa el nombre de la base o `none`. Nombres que no coinciden con los patrones se agrupan como `other`.

## Indicadores de aproximación

| Endpoint | Campo | Valor | Motivo |
| --- | --- | --- | --- |
| `/stats/summary` | `profitLossIsApproximation` | `true` | El P/L valora las posiciones actuales al precio del último registro del rango. |
| `/stats/evolution` | `isApproximation` | `true` | La línea constante `investedLine` usa el coste actual como referencia para toda la serie. Cada punto usa sus propios totales y costes guardados. |
| `/stats/attribution` | `isApproximation` | `false` | Las contribuciones calculables usan el precio y la cantidad propios de cada registro. La cobertura figura en las contribuciones y el residuo. |
| `/stats/items` | `isApproximation` | `true` | El P/L usa los precios del último registro y las posiciones actuales. El precio de equilibrio es teórico. |
| `/stats/items/{itemId}/history` | `isApproximation` | `false` | Cada punto usa el precio y la cantidad de su registro. |
| `/stats/composition` | `isApproximation` | `false` | Las cantidades y valores corresponden al registro seleccionado. Las categorías se infieren del nombre. |
| `/stats/registros/{registroId}` | `isApproximation` | `false` | Muestra cantidades y valores del propio registro. |

## Actividad de sesiones

Cada fila de `sessions` del usuario autenticado equivale a un inicio de sesión. El rango `from`/`to` incluye las sesiones creadas en esas fechas de Madrid, incluidos ambos extremos. Las fechas persistidas en UTC se devuelven en ISO 8601 con offset de Madrid.

- `sessions.byClient` agrupa por `clientType` (`web`, `desktop` o `android`) y devuelve `device: null`. `sessions.byClientAndDevice` desglosa cada cliente por `device`, que puede ser nulo cuando el cliente omitió `deviceName`.
- Cada grupo devuelve `count`, `firstLoginAt`, `lastLoginAt`, `lastUsedAt` y `activeCount`. `lastUsedAt` es el último refresh o, cuando no hubo refresh, el login. `activeCount` cuenta las sesiones del grupo vigentes y sin revocar al consultar. Las caducadas y revocadas siguen contando como logins mientras se conserven sus filas.
- `sessions.months` devuelve `{ start, count }` por mes con logins, en orden cronológico. `start` corresponde a la medianoche local del primer día del mes. Sin filas en el rango, las tres listas quedan vacías.

El histórico de inicios de sesión está sujeto a la política de retención de autenticación. [Caducidad, revocación y limpieza](auth.md#caducidad-y-revocación).

## Comisiones de venta y equilibrio

`MarketFees` configura los porcentajes y el mínimo. El equilibrio (`breakEven` en `items`) es el precio bruto unitario teórico que permite recuperar el coste medio de compra actual tras la comisión de venta.

- **Steam.** El precio guardado representa lo pagado por el comprador. Por defecto, al neto del vendedor se le suma el 5 % de Steam con mínimo 0,01 por unidad y el 10 % de CS2 sobre el mismo neto. El modelo no aplica un mínimo adicional del juego ni reproduce redondeos por moneda. [FAQ de Steam Community Market](https://help.steampowered.com/en/faqs/view/61F0-72B7-9A18-C70B).
- **CSFloat.** El valor por defecto aplica un 2 % al vendedor sobre el precio bruto. No incluye costes de retirada. El porcentaje no está confirmado en fuente primaria. [Ficha de CSFloat en SteamDB](https://steamdb.com/en/markets/csfloat), [ficha de CSFloat en CSDB](https://csdb.gg/trading-site/csfloat/).
- **Buff.** El valor por defecto aplica un 2,5 % al vendedor sobre el precio bruto. El porcentaje no está confirmado en una fuente primaria.

| Clave | Valor por defecto | Rango válido |
| --- | ---: | --- |
| `MarketFees:SteamFeePercent` | `5` | `0..100` |
| `MarketFees:SteamCs2FeePercent` | `10` | `0..100` |
| `MarketFees:SteamMinimumFee` | `0.01` | `>= 0` |
| `MarketFees:CSFloatSellerFeePercent` | `2` | `0..<100` |
| `MarketFees:BuffSellerFeePercent` | `2.5` | `0..<100` |

## Estadísticas pendientes de datos

| Estadística | Dato requerido |
| --- | --- |
| P/L realizado y coste de lo vendido | Compras y ventas con fecha, precio, cantidad y comisiones, o coste de cada lote persistido. |
| TWR, MWR, IRR, y rentabilidades ajustadas por compras o ventas | Flujos de cartera con fecha, importe y signo, más valoraciones en los cortes requeridos. |
| Fecha de compra o venta, rotación y duración de posiciones | Transacciones de inventario con alta, baja y cantidad por fecha. |
| Clasificación de catálogo exhaustiva | Identificadores oficiales de tipo, arma, desgaste y variante guardados junto al ítem. |
