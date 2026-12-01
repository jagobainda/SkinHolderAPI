# API de estadísticas

Las 11 rutas bajo `/stats` son GET y requieren autenticación. La API toma el usuario del claim `sub`. Los registros y los precios se consultan dentro de ese usuario. Un registro solicitado por ID que no existe o pertenece a otro usuario devuelve `404`. Una consulta inválida devuelve `400` con `ValidationProblemDetails`. Las consultas válidas sin datos devuelven `200` con colecciones vacías, métricas nulas y conteos de cero según corresponda.

## Parámetros

| Parámetro | Valores y comportamiento |
| --- | --- |
| `market` | `steam`, `gamerpay`, `csfloat` o `all`. Por defecto `all`. Las métricas se devuelven por mercado. |
| `from`, `to` | Fechas exactas `yyyy-MM-dd` en Madrid desde `1900-01-01`, ambas inclusive. Con solo `from`, el final es hoy en Madrid. Con solo `to`, el inicio es el primer registro del usuario. Si el corte precede al primer registro o el usuario carece de histórico, se devuelve una respuesta vacía. Si el rango explícito o inferido supera cinco años de calendario, se devuelve `400`. Si se omiten los dos parámetros, se consulta todo el histórico. |
| `granularity` | `day`, `week` o `month`. Sin este parámetro la serie tiene un punto por registro. |
| `page`, `pageSize` | Página desde 1 y tamaño entre 1 y 100. Por defecto 1 y 50. |
| `period`, `limit` | Para movers, `1d`, `7d`, `30d`, `90d` o `1y` y un máximo por ranking entre 1 y 100. Por defecto `7d` y 10. |
| `registroId`, `compareTo`, `itemId` | Identificadores positivos. `compareTo` admite cualquier otro registro propio. `itemId` identifica un artículo del catálogo. |

## Catálogo

| Endpoint | Parámetros | Estadísticas |
| --- | --- | --- |
| `/stats/summary` | `market`, `from`, `to` | Último valor bruto guardado por mercado, mejores mercados por valor, invertido y P/L frente a ese coste, ítems distintos, unidades, número de registros y primero/último del rango. Incluye cambios frente al registro anterior, 7/30/90 días, un año y el primer registro del rango. Devuelve máximo y mínimo con fecha y drawdown actual desde el máximo. |
| `/stats/evolution` | `market`, `from`, `to`, `granularity` | Serie de totales guardados y línea de invertido actual. Incluye drawdown por mercado y peor episodio con pico, valle y primera recuperación. Ofrece rentabilidades, mejor y peor periodo, volatilidad, porcentaje de periodos positivos y rachas para días, semanas y meses. |
| `/stats/attribution` | `registroId`, `compareTo`, `market` | Compara el registro indicado con el anterior o con `compareTo`. Clasifica los ítems por presencia en ambos registros y estima sus contribuciones absolutas y relativas. Incluye cambio total real y residuo por mercado. Sin anterior devuelve comparación e impactos vacíos. |
| `/stats/markets` | `market`, `from`, `to` | Serie de spreads y ratios entre totales de mercados. En el último registro del rango cuenta ganadores, ítems comparables y empates, y devuelve los diez mayores spreads por ítem. El ranking usa todos los ítems con precios comparables guardados en el registro, incluidos los vendidos. Incluye bruto, neto estimado, comisión de venta y cobertura por unidades para la liquidación de posiciones actuales. Con un solo mercado, `history` y `topSpreads` son colecciones vacías. |
| `/stats/items` | `market`, `from`, `to`, `page`, `pageSize` | Posiciones actuales ordenadas por identificador con cantidad, precio medio de compra, invertido, último precio y valor, P/L bruto, peso, variación frente al anterior y 7/30 días, máximo y mínimo de precio con fecha y precio unitario de equilibrio tras comisión. Resume valores, P/L y conteos de posiciones en beneficio, pérdida, equilibrio y sin precio sobre toda la cartera. |
| `/stats/items/{itemId}/history` | `market`, `from`, `to` | Precio unitario observado y valor estimado por registro y mercado. Solo aparecen registros que contienen una observación del ítem. Un ítem sin posición ni observaciones propias produce nombre nulo e histórico vacío. |
| `/stats/movers` | `market`, `period`, `limit` | Cuatro rankings por mercado. Subidas y bajadas frente al corte, ordenadas por porcentaje de precio o por cambio estimado de valor. Requiere precio en ambas fechas. |
| `/stats/composition` | `market`, `from`, `to` | Ítems distintos, unidades y valor por tipo, desgaste, StatTrak™, Souvenir y arma. Concentración top 1/5/10, HHI y curva de Pareto. |
| `/stats/activity` | `from`, `to` | Conteos por mes y por día con registros para el heatmap, intervalo medio y mayor hueco con fechas. `sessions` incluye los inicios de sesión por cliente, dispositivo y mes. |
| `/stats/registros` | `market`, `from`, `to`, `page`, `pageSize` | Registros paginados del más reciente al más antiguo, totales por mercado y variación frente al anterior real, aunque el anterior quede fuera de la página o del rango. |
| `/stats/registros/{registroId}` | `market` | Totales guardados y desglose de los precios por ítem con nombre, cantidad actual y valor estimado. |

## Fechas y cálculos

- `registros.fechahora` es la hora de pared guardada en Europe/Madrid. La API devuelve fechas ISO 8601 con offset de Madrid mediante `SpainTime.ToOffset`. Empata por ID y agrupa por calendario local. Las semanas ISO empiezan el lunes. La actividad mide el tiempo transcurrido entre instantes con offset. Las horas repetidas durante el cambio de otoño quedan sujetas al offset que asigna `SpainTime` al valor guardado.
- Elige el último registro del rango como referencia actual. Las comparaciones de 1, 7, 30 y 90 días o un año restan el periodo de la fecha y hora de ese registro en el calendario de Madrid y buscan el último registro del rango en esa fecha y hora o antes. Un año equivale a un año de calendario. `summary` devuelve el ID y la fecha base en `changes.<periodo>.baseline`, `items` en `baselines.<periodo>` y `movers` en `baseline`. Si falta un registro base, la referencia y el cambio quedan nulos. Si existe la base pero falta un precio o total necesario, se devuelve la referencia y el cambio de ese mercado queda nulo.
- Un precio o total de mercado cero representa falta de dato. Solo se consideran importes de mercado positivos. La API conserva el registro y devuelve nulo para ese valor, sin sustituirlo por otra fecha. Los faltantes quedan fuera de extremos, medias, comparaciones y rankings. Los empates de máximos/mínimos devuelven la primera observación del rango y los empates de mercado ganador se contabilizan aparte.
- `change.absolute` es valor final menos valor inicial. Los porcentajes se expresan en puntos porcentuales. La base cero produce porcentaje nulo. Los ratios son cocientes y el HHI es la suma de cuadrados de las cuotas en escala 0–1. Pareto empieza en (0, 0) y considera los ítems con valor disponible en orden descendente. El dinero usa `decimal`, conserva las unidades monetarias guardadas y se devuelve sin redondeo adicional ni conversión de divisas.
- Los totales de cartera guardados usan las cantidades que tenía el cliente al crear cada registro. El invertido usa el coste actual, Σ cantidad × precio medio de compra de las posiciones actuales, con el cero tal como se guardó. Compararlo con un total histórico o usarlo como línea histórica es una aproximación. Si varias posiciones tienen el mismo ID de catálogo, se suman sus cantidades y costes y se usa el precio más reciente por ID de fila dentro de cada registro.
- Valor por ítem = precio del registro × cantidad actual. Los valores, pesos, P/L, grupos y rankings que usan esa valoración están marcados como aproximación. El peso, el top N y el HHI usan como denominador el valor de las posiciones con precio en ese mercado. Los conteos de composición incluyen posiciones sin precio. Los grupos sin precios devuelven valor nulo.
- En evolución, cada cierre es el último registro del periodo para todos los mercados. La rentabilidad simple requiere cierres con valor en dos periodos de calendario consecutivos. Los periodos sin registro se omiten, los que tienen registro sin base válida devuelven rentabilidad nula y los periodos parciales del rango pueden participar. Volatilidad = desviación típica poblacional de las rentabilidades observadas en puntos porcentuales, sin anualizar y con al menos dos observaciones. El porcentaje positivo incluye los retornos de cero en su denominador. Un retorno cero, nulo o un hueco corta la racha. La racha actual termina en el último periodo con registro y usa signo negativo para caídas consecutivas.
- El drawdown usa el máximo observado hasta cada registro desde el inicio del rango. El porcentaje es negativo por debajo del pico. El peor episodio se calcula sobre todos los registros del rango aunque la vista solo muestre cierres de periodo. La recuperación es el primer registro posterior al valle que alcanza el valor del pico. Si nunca hubo caída o falta un valor de referencia, el episodio es nulo.
- En atribución, la contribución aproximada es Δprecio × cantidad actual y su cuota usa el cambio real total como denominador. `new` y `disappeared` significan presencia de fila en uno de los dos registros. Sin precios comparables la contribución es nula. El residuo resta la suma de contribuciones calculables al cambio real y puede recoger cambios de cantidades y falta de cobertura. Los precios pueden llegar después del total, ya que el cliente escribe ambos por separado.
- El spread histórico con `market=all` usa las parejas Steam/GamerPay, Steam/CSFloat y GamerPay/CSFloat en ese orden. Su signo es el primer mercado menos el segundo y el ratio es primero dividido por segundo. El spread por ítem es su mayor precio menos su menor precio disponible, con al menos dos mercados comparables. Los ganadores se cuentan por mayor precio bruto individual cuando hay un ganador único.
- El parser infiere el tipo desde el market hash name de Steam guardado en `items.nombre`. Los tipos son `knife`, `gloves`, `weaponSkin`, `sticker`, `container`, `capsule`, `agent`, `patch`, `graffiti`, `musicKit`, `charm` y `other`. Reconoce cápsulas históricas de Majors por año y sufijo `Legends`, `Challengers`, `Returning Challengers`, `Minor Challengers` o `Contenders`, con variante opcional `(Holo/Foil)` o `(Foil)`. El desgaste se agrupa en `FN`, `MW`, `FT`, `WW`, `BS` o `none`. En StatTrak™ y Souvenir los grupos son `true` y `false`. El grupo de arma usa el nombre de la base o `none`. Nombres que no coinciden con los patrones se agrupan como `other`.

## Actividad de sesiones

Cada fila de `sessions` del usuario autenticado equivale a un inicio de sesión. El rango `from`/`to` incluye las sesiones creadas en esas fechas de Madrid, incluidos ambos extremos. Las fechas persistidas en UTC se devuelven en ISO 8601 con offset de Madrid.

- `sessions.byClient` agrupa por `clientType` (`web`, `desktop` o `android`) y devuelve `device: null`. `sessions.byClientAndDevice` desglosa cada cliente por `device`, que puede ser nulo cuando el cliente omitió `deviceName`.
- Cada grupo devuelve `count`, `firstLoginAt`, `lastLoginAt`, `lastUsedAt` y `activeCount`. `lastUsedAt` es el último refresh o, cuando no hubo refresh, el login. `activeCount` cuenta las sesiones del grupo vigentes y sin revocar al consultar. Las caducadas y revocadas siguen contando como logins mientras se conserven sus filas.
- `sessions.months` devuelve `{ start, count }` por mes con logins, en orden cronológico. `start` corresponde a la medianoche local del primer día del mes. Sin filas en el rango, las tres listas quedan vacías.

El histórico de inicios de sesión está sujeto a la política de retención de autenticación. [Caducidad, revocación y limpieza](auth.md#caducidad-y-revocación).

## Comisiones de venta y liquidación

`MarketFees` configura los porcentajes y el mínimo. La estimación aplica el coste a cada unidad con precio del último registro seleccionado y lo multiplica por la cantidad actual. `pricedUnits` y `holdingUnits` muestran la cobertura. Si queda alguna unidad sin precio, el neto cubre solo las unidades valorables. El equilibrio es el precio bruto unitario teórico que permite recuperar el coste medio de compra actual.

- **Steam.** El precio guardado representa lo pagado por el comprador. Por defecto, al neto del vendedor se le suma el 5 % de Steam con mínimo 0,01 por unidad y el 10 % de CS2 sobre el mismo neto. Para obtener el neto se invierte esa fórmula. Por encima del mínimo el neto equivale a bruto ÷ 1,15. El modelo no aplica un mínimo adicional del juego ni reproduce redondeos por moneda. El resultado representa saldo del monedero Steam. [FAQ de Steam Community Market](https://help.steampowered.com/en/faqs/view/61F0-72B7-9A18-C70B).
- **CSFloat.** El valor por defecto aplica un 2 % al vendedor sobre el precio bruto. No incluye costes de retirada. El porcentaje no está confirmado en fuente primaria. [Ficha de CSFloat en SteamDB](https://steamdb.com/en/markets/csfloat), [ficha de CSFloat en CSDB](https://csdb.gg/trading-site/csfloat/).
- **GamerPay.** Se conserva como mercado histórico. Tras su cierre en mayo de 2026, `saleFee`, `netValue` y `breakEven` son nulos. La liquidación devuelve el motivo `marketClosed`. [Anuncio de GamerPay](https://x.com/GamerPayGG/status/2049833281282028005).

| Clave | Valor por defecto | Rango válido |
| --- | ---: | --- |
| `MarketFees:SteamFeePercent` | `5` | `0..100` |
| `MarketFees:SteamCs2FeePercent` | `10` | `0..100` |
| `MarketFees:SteamMinimumFee` | `0.01` | `>= 0` |
| `MarketFees:CSFloatSellerFeePercent` | `2` | `0..<100` |

## Despliegue y migración MySQL

Aplica `Utils/Migrations/002_stats_indexes.sql` una sola vez sobre `SkinHolderDB` antes de arrancar la API (es independiente de `Utils/Migrations/001_auth.sql`, pero conviene aplicar ambas migraciones antes del arranque). Crea los cuatro índices compuestos que soportan las consultas de `/stats/*`. Para instalaciones nuevas, `Utils/create_db_mysql.sql` ya incluye esos mismos índices.

## Estadísticas pendientes de datos

| Estadística | Dato requerido |
| --- | --- |
| Valor exacto por ítem en un registro pasado y atribución exacta por precio y cantidad | Cantidad por ítem en cada snapshot, incluidos los ítems retirados de la cartera. |
| Coste e inversión históricos, P/L realizado y coste de lo vendido | Compras y ventas con fecha, precio, cantidad y comisiones, o coste de cada lote persistido. |
| TWR, MWR, IRR, y rentabilidades ajustadas por compras o ventas | Flujos de cartera con fecha, importe y signo, más valoraciones en los cortes requeridos. |
| Fecha de compra o venta, rotación y duración de posiciones | Transacciones de inventario con alta, baja y cantidad por fecha. |
| Valor neto efectivo de ejecución, conversión monetaria y costes de retirada | Ventas liquidadas, moneda del precio, comisiones efectivas y tipos de cambio correspondientes. |
| Clasificación de catálogo exhaustiva | Identificadores oficiales de tipo, arma, desgaste y variante guardados junto al ítem. |
