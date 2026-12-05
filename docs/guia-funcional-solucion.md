# Guía funcional de la solución ST1Savall

> Documento generado a partir de la implementación actual. Describe las funciones disponibles; los permisos efectivos y los datos mostrados dependen del usuario autenticado, de Sage 50 y de la configuración de la API.

## Visión general

ST1Savall es una solución .NET 9 para gestionar contenedores, obras, solicitudes de servicio, planificación de rutas y documentos comerciales. La misma interfaz Razor se publica en web y se ejecuta como aplicación híbrida para Windows y Android. Su backend centraliza seguridad, persistencia, integración con Sage 50, correo, DeCA, Wialon, mapas y generación de PDF.

| Proyecto | Tipo | Responsabilidad |
|---|---|---|
| `ST1Savall` | .NET MAUI Blazor Hybrid | Aplicación instalable para Windows/Android (con objetivos también preparados para iOS, MacCatalyst y Tizen). Aloja las pantallas compartidas dentro de un WebView y dispone de captura/OCR de tiques. |
| `ST1Savall.Shared` | Razor Class Library | Interfaz común: rutas, layouts, menú, autenticación abstraída, modelos/DTO, componentes y todas las páginas Razor. |
| `ST1Savall.Web` | ASP.NET Core Blazor | Portal web: hospeda los mismos componentes compartidos y resuelve la autenticación y sesión en navegador. |
| `ST1Savall.API` | ASP.NET Core Web API | API autenticada, Entity Framework/migraciones, datos de negocio e integraciones (Sage 50, DeCA, correo, PDF, Wialon, Mapbox, Azure Document Intelligence y FTPS). |

### Perfiles, navegación y opciones globales

El menú lateral se adapta al usuario. Si el técnico asociado al usuario tiene el cargo **Conductor**, únicamente se presenta **Servicios > Mis servicios**. Los demás usuarios tienen los grupos descritos más abajo. En todos los perfiles se dispone de inicio/cierre de sesión y del selector de tema visual: Blazing Berry, Blazing Dark, Office White, Purple, Fluent Light y Fluent Dark.

Las pantallas de mantenimiento usan rejillas DevExpress: búsqueda, ordenación y edición en línea o mediante formularios según la entidad. Las páginas de listado que lo requieren conservan el flujo de vuelta desde sus formularios. Las acciones de borrado, alta o edición se realizan contra la API autenticada.

## Páginas generales

| Ruta / página | Funcionalidad |
|---|---|
| `/` — `Home` | Cuadro de mando de solicitudes: carga solicitudes, estados, tareas, operarios, obras y clientes; muestra contadores por estado. Permite consultar avisos de inicio, confirmar/generar servicios periódicos y lanzar la generación de albaranes pendientes. También sincroniza ausencias de operarios. |
| `/login` — `Login` | Inicio de sesión. Valida el usuario contra el servicio de usuarios y asocia el técnico/operario correspondiente. |
| `/configuracion/api` — `ConfiguracionApi` | Configura la dirección del backend empleada por el cliente instalado; es necesaria para que la aplicación MAUI pueda conectar a la API. |
| `/counter` — `Counter` | Página de ejemplo/diagnóstico del contador, sin función de negocio. |

## Menú Maestros

| Opción / página | Funcionalidad detallada |
|---|---|
| **Contenedores** — `/modelos/contenedores` | Inventario de contenedores: alta, modificación y baja; relación con tipo, obra y planta. Permite abrir el mapa filtrado de contenedores y consulta las solicitudes que contienen cada unidad. |
| **Tipos de contenedores** — `/modelos/contenedores-tipos` | Catálogo de clases de contenedor para su selección en obras, solicitudes y operaciones de recogida/entrega. |
| **Obras / Precios** — `/modelos/obrasmnto` | Listado de obras activas procedentes de Sage, con búsqueda, creación, edición, duplicado y enlace a mapas. Desde aquí se abre el mantenimiento completo de la obra. |
| **Formulario de obra** — `/modelos/obrasmnto/edit[/{Codigo}]` | Alta o edición de una obra. Agrupa los datos generales y de facturación, cliente/contactos, dirección y población, zona, horarios, OVP, artículos, tarifas y precios especiales. Gestiona periodicidades de servicio, movimientos/entregas de obra y consulta servicios o albaranes asignados antes de modificarla. Puede crear poblaciones y navegar a la localización en mapas. |
| **Servicios recurrentes** — `/modelos/servicios-recurrentes` | Revisa las periodicidades activas de obras, sincroniza/genera solicitudes recurrentes y permite saltar a la ficha de la obra o solicitud implicada. |
| **Clientes** — `/modelos/clientes` | Consulta paginada de clientes Sage 50, con filtro y acceso al formulario de creación/edición. |
| **Formulario de cliente** — `/modelos/clientes/edit[/{Codigo}[/{Clienteerp}]]` | Gestiona datos comerciales y fiscales del cliente, forma de pago, moneda, IVA, población, contactos y direcciones de envío. Ofrece alta de códigos postales, selección de datos Sage y navegación a mapa. |
| **Estados** — `/modelos/estados` | Define los estados de las solicitudes, su orden/uso de filtrado y la configuración asociada. La pantalla comprueba autorización antes de permitir cambios. |
| **Poblaciones** — `/modelos/poblaciones` | Mantenimiento de códigos postales y municipios. Puede actuar como selector cuando se abre desde un formulario y devuelve la población elegida; incluye enlace de geolocalización. |
| **Plantas** — `/modelos/plantas` | Gestiona plantas, incluida su posición; permite trasladar/asignar referencias cuando procede y abrir su posición en mapas. |
| **Motivos de aplazamiento** — `/modelos/motivos` | Catálogo de motivos usados al aplazar o anular una tarea/solicitud. |
| **Camiones** — `/modelos/camiones` | Identificación y mantenimiento de la flota; es la fuente de selección para operarios/conductores y servicios. |
| **Zonas** — `/modelos/zonas` | Catálogo de zonas operativas aplicable a obras, tarifas y planificación. |
| **Tarifas** — `/modelos/tarifas` | Define tarifas y precios por artículo, organizados por zona y usados para valorar solicitudes y obras. |
| **Mapa de contenedores** — `/modelos/contenedores/mapa` | Vista cartográfica de los contenedores, con datos de obra/solicitud y artículos de tipo contenedor. Se abre desde Contenedores con su contexto de filtro. |
| **Selector de obra** — `/modelos/obras/selector` | Buscador reutilizable de obras. Devuelve la obra al formulario solicitante mediante `returnUrl`; no es una entrada principal del menú. |

## Menú Laboral

| Opción / página | Funcionalidad detallada |
|---|---|
| **Operarios** — `/modelos/operarios` | Gestión de personal operativo: cargo, planta y camión, así como jornadas, descansos y ausencias. Permite crear, editar y eliminar ausencias asociadas. |
| **Cargos** — `/modelos/cargos` | Catálogo de puestos/cargos; el cargo «Conductor» determina la navegación limitada del perfil conductor. |
| **Usuarios** — `/laboral/usuarios` (también `/modelos/usuarios`) | Administración de credenciales y vinculación con cliente/técnico u operario. Permite altas, edición, bajas y cambio de contraseña. |

## Menú Servicios

| Opción / página | Funcionalidad detallada |
|---|---|
| **Solicitudes** — `/modelos/solicitudes` | Bandeja de solicitudes de servicio con filtros de estado, tareas y operarios, contadores y operaciones de crear, editar, duplicar o eliminar. Enlaza directamente con planificación y programación. |
| **Formulario de solicitud** — `/modelos/solicitudes/edit[/{Id}]` | Núcleo operativo. Recoge cliente, obra, tarea, fechas, prioridad, operario/conductor, ubicación, contenedores y artículos, tarifas y observaciones. Calcula o actualiza ruta y siguiente hueco; controla saldo de entrega de obra, OVP, DeCA/QR, albaranes y reprogramaciones. Permite crear cliente/obra durante el flujo y vuelve a la pantalla de origen. |
| **Planificación** — `/servicios/planificacion` | Vista de servicios para planificar por fechas y operarios. Filtra por estados y permite abrir cada solicitud para ajustar la agenda; enlaza con la programación secuencial. |
| **Programación** — `/servicios/asignacion-secuencial` | Planificador de lote: selecciona solicitudes, conductor y fecha/hora; propone el siguiente hueco, calcula rutas y aplica planificación/asignación de conductor sobre varias solicitudes. |
| **Tareas** — `/modelos/tareas` | Catálogo de tipos de trabajo. Define las operaciones disponibles, incluidas las que generan albarán. |
| **Transiciones de tareas** — `/modelos/tareas-relaciones` | Configura las tareas de origen/destino permitidas para controlar cambios de una operación a otra. |
| **Asignación de tareas** — `/servicios/asignacion-tareas` | Asigna o cambia la tarea de solicitudes con contenedores, usando las relaciones/transiciones configuradas y el contexto de la obra. |
| **Mis servicios** — `/servicios/mis-servicios` | Bandeja móvil del conductor/técnico. Lista sus servicios y permite iniciar, finalizar o cancelar inicio/finalización. Gestiona la emisión, descarga y QR de documentos DeCA cuando son aplicables, y abre el detalle o la firma. |
| **Detalle del servicio** — `/servicios/mis-servicios/{Id}` | Ejecución de un servicio individual: datos de obra/cliente, planificación, observaciones, series de contenedores, GPS, albaranes, OVP, motivo de anulación, DeCA, firma y fotos de entrega/recogida. Las fotos se recuperan con `HttpClient` autenticado y se muestran en el visor integrado. |
| **Firma de solicitud** — `/servicios/mis-servicios/{Id}/firma` | Captura la firma y datos de cierre: series, báscula, observaciones y foto. En la app nativa puede usar cámara o selector; carga la foto y firma en la solicitud mediante la API autenticada y ofrece visor integrado. |
| **Ubicación de camiones** — `/servicios/ubicacion-camiones` | Consulta ubicaciones de flota desde Wialon y puede solicitar la URL del portal de seguimiento configurado. |
| **Adjudicar Kg Plantas** — `/servicios/adjudicar-kg-plantas` | Ejecuta el proceso de adjudicación de kilos a plantas a partir de albaranes de venta y muestra el resultado del proceso. |

## Menú Documentos

| Opción / página | Funcionalidad detallada |
|---|---|
| **Albaranes de venta** — `/servicios/albaranes-venta` | Consulta y control de albaranes generados en Sage 50. Filtra por empresa y otros criterios, carga cliente, artículos, forma de pago, obra/dirección de envío y movimientos de entrega para revisar o completar el documento. |
| **Envío de albaranes** — `/servicios/albaranes-correo` | Bandeja de albaranes pendientes o enviados. Permite seleccionar y ejecutar el envío por correo, mostrando un resumen final. |
| **Envío de facturas** — `/servicios/facturas-correo` | Equivalente para facturas: consulta pendientes/enviadas, localiza la ruta de origen del PDF y ejecuta el envío con resumen de resultados. |
| **Series de Sage** — `/servicios/series-sage50` | Consulta/gestiona contadores y series de documentos de Sage 50, filtrables por empresa. |
| **Campos adicionales (Anteriores)** — `/servicios/campos-adicionales-albaranes` | Proceso heredado no visible en el menú actual. Valida autorización y procesa campos adicionales de albaranes existentes. |
| **Precios especiales por obra** — `/servicios/precios-especiales-obra` | Pantalla de compatibilidad no visible en el menú; el mantenimiento activo se integra en la ficha de obra. |

## Menú Informes y Configuración

| Opción / página | Funcionalidad detallada |
|---|---|
| **Informes** — `/servicios/informes` | Filtra solicitudes por estado, operario y fechas, muestra indicadores (total, hoy, pendientes/finalizadas) y solicita a la API el informe resultante. |
| **Parámetros** — `/modelos/parametros` | Configuración operativa y de integraciones: valores de negocio, estados, generación documental y conexión Sage. Permite elegir instancia/empresa/ejercicio de Sage y verificar la conexión. Requiere autorización. |
| **Conexión API** — `/configuracion/api` | Ajuste local del extremo de API para el cliente MAUI; no sustituye los parámetros de negocio del servidor. |

## Componentes y páginas de infraestructura

| Elemento | Función |
|---|---|
| `MainLayout`, `LoginLayout`, `Drawer`, `NavMenu` | Estructura visual, menú responsivo, sesión, selector de tema y adaptación por perfil. |
| `RedirectToLogin` | Redirige usuarios no autenticados al inicio de sesión. |
| `UnsavedChangesGuard` | Advierte antes de abandonar formularios con cambios pendientes. |
| `FirmaSolicitudEditor` | Editor de la firma manuscrita reutilizado en el cierre de servicios. |
| `FilterRadioListPickerItem` | Control reutilizable de selección/filtro para listas. |
| `Routes` y `App` | Enrutamiento de componentes compartidos y raíz de la aplicación. |

## Alcance del backend

La API expone controladores por cada maestro y proceso: clientes, obras, contenedores, tareas, estados, operarios, usuarios, solicitudes, planificación, periodicidades, entregas, albaranes, facturas, DeCA, Sage 50, Wialon y tiques de pesaje. Los servicios internos realizan el cálculo de rutas, planificación, generación de albaranes y PDF, almacenamiento FTPS, correo SMTP, OCR/Azure Document Intelligence y sincronización periódica de obras. Las migraciones mantienen el esquema de aplicación: solicitudes, planificación, firmas/fotos, tarifas, periodicidades, documentos, movimientos de entrega y configuración.

La biblioteca compartida define los contratos que cruzan los cuatro proyectos (por ejemplo solicitud, obra, contenedor, tarifa, albarán, factura, operario y DeCA), de modo que web y MAUI usan la misma lógica de presentación y el mismo modelo de datos.

---

# Catálogo detallado de pantalla, grupos y controles

Esta sección funciona como índice de uso. En cada entrada se indica el objetivo de la pantalla, cómo se organiza y qué controles intervienen. Las acciones de edición se comunican siempre con el controlador de la API del recurso correspondiente y requieren sesión válida.

## Convenciones de los componentes

| Componente | Uso en la solución |
|---|---|
| **Cabecera de página** | Título, descripción, botón «Volver» y, cuando aplica, acciones de alto nivel (nuevo, programación o planificación). |
| **Rejilla de datos (`DxGrid`)** | Tabla con columnas, ordenación, filtro/búsqueda, paginación o carga de datos, selección de filas y comandos de alta, edición, guardado y borrado. Es el control dominante de los mantenimientos. |
| **Formulario/editores DevExpress** | Campos de texto, numéricos, fecha/hora, listas desplegables, selectores de búsqueda, casillas y validación. Alimentan el modelo que se guarda en la API. |
| **Pestañas (`DxTabs`)** | Separan datos complejos en grupos funcionales. Su contenido se carga o activa sin abandonar el formulario. |
| **Ventana modal (`DxPopup`)** | Confirmaciones, selección de una entidad, edición secundaria o resumen de un proceso, preservando el contexto de la pantalla principal. |
| **Botones de acción (`DxButton`)** | Ejecutan altas, guardados, borrados, cálculos, envíos, navegación o procesos de lote. Las acciones destructivas o de proceso normalmente solicitan confirmación. |
| **Indicador/mensajes** | Estado de carga, errores de API, avisos y resultado de una operación. No representan datos de negocio persistentes. |
| **Mapa/visor integrado** | Muestra geolocalización, rutas o ficheros (fotos/documentos) dentro de la experiencia de la aplicación. Las fotos de solicitud se descargan mediante `HttpClient` autenticado, nunca mediante una URL absoluta derivada de la base del cliente. |

## 1. Inicio, acceso y configuración de cliente

### Inicio — `Home` (`/`)

**Finalidad.** Es la entrada para personal no conductor y reúne la situación operativa de las solicitudes.

**Grupos.**

1. **Resumen por estado:** tarjetas/contadores construidos a partir del catálogo de estados y de las solicitudes cargadas. Cada contador representa la carga de trabajo de ese estado.
2. **Avisos de inicio:** comunica al usuario servicios iniciados o avisos pendientes y registra su visualización.
3. **Servicios periódicos:** detecta periodicidades pendientes de confirmar y permite generar/confirmar las solicitudes que correspondan.
4. **Documentación pendiente:** acción para generar albaranes pendientes de las solicitudes que lo requieran.
5. **Sincronización operativa:** acción de actualización de ausencias de operarios para que la planificación tenga datos vigentes.

**Controles.** Tarjetas de indicador, listas/tabla de avisos, botones de proceso, mensajes de resultado y enlaces a solicitudes. No es un mantenimiento de datos maestros.

### Acceso — `Login` (`/login`)

**Finalidad.** Autentica al usuario y determina su contexto de uso.

**Controles.** Campos de usuario y contraseña, botón de iniciar sesión, validación/mensaje de error y estado de espera. Tras autenticarse, la aplicación consulta el técnico asociado; si es conductor, el menú se restringe a Mis servicios.

### Conexión API — `ConfiguracionApi` (`/configuracion/api`)

**Finalidad.** Define el extremo de API para el cliente nativo, de forma independiente de los parámetros de negocio del servidor.

**Controles.** Campo de URL/base de API, validación de formato/conectividad, acción de guardar y mensajes de confirmación/error.

### Contador — `Counter` (`/counter`)

Pantalla de ejemplo técnico: muestra un valor y un botón para incrementarlo. No pertenece a ningún flujo de negocio ni aparece en el menú de producción.

## 2. Maestros

### Contenedores — `ContenedoresCrud` (`/modelos/contenedores`)

**Grupos:** cabecera; herramientas de consulta; rejilla de contenedores; editor de fila/formulario; acceso al mapa.

**Controles y operaciones.** Botón de nuevo, columna de acciones de editar/eliminar, rejilla con datos identificativos y relaciones (tipo, obra y planta), listas de selección para dichas relaciones y botón «Mapa de contenedores». Consulta además solicitudes que contienen el contenedor para evitar operar sin contexto.

### Tipos de contenedores — `ContenedoresTiposCrud` (`/modelos/contenedores-tipos`)

**Grupos:** cabecera y catálogo.

**Controles y operaciones.** Rejilla editable de tipos, edición de descripción/propiedades del tipo, alta, guardado, cancelación y baja. Alimenta los desplegables de contenedor y solicitud.

### Mapa de contenedores — `MapaContenedores` (`/modelos/contenedores/mapa`)

**Grupos:** cabecera contextual, filtros/datos del mapa y superficie cartográfica.

**Controles y operaciones.** Botón de vuelta al listado de origen, control de mapa con marcadores, información de contenedor/obra/solicitud y filtros recibidos desde Contenedores. Carga la clasificación de artículos usada como contenedor para interpretar los elementos representados.

### Obras / Precios — `ObrasMnto` (`/modelos/obrasmnto`)

**Grupos:** cabecera, filtros de obra no finalizada, listado y comandos de registro.

**Controles y operaciones.** Buscador/rejilla de obras Sage, interruptor o criterio de obras finalizadas, acciones **Nueva**, **Editar**, **Duplicar** y **Mapa**. La duplicación abre el mismo formulario con contexto de copia y nunca modifica la original.

### Formulario de obra — `ObrasMntoEdit` (`/modelos/obrasmnto/edit[/{Codigo}]`)

**Finalidad.** Centraliza todo el mantenimiento ampliado de una obra. Es la pantalla con mayor número de dependencias.

**Pestañas o bloques funcionales:**

1. **Datos generales:** código, denominación, cliente, contactos, dirección, población, zona y datos básicos. Incluye búsquedas y accesos para crear/seleccionar población o consultar ubicación.
2. **Condiciones comerciales:** forma de pago, artículos, tarifas y configuración de precios. Los selectores se nutren de Sage 50 y del maestro de zonas/tarifas.
3. **Precios especiales:** cabecera y líneas específicas de precio por artículo/obra; rejillas subordinadas para añadir, modificar o quitar líneas.
4. **Horarios y servicio:** horario de obra y reglas operativas para la ejecución del servicio.
5. **Periodicidad:** configuración de recurrencia y días aplicables; conecta con la generación de servicios recurrentes.
6. **OVP:** registros de ocupación de vía pública ligados a la obra.
7. **Entregas/movimientos:** historial y saldo de entregas, con altas, cambios y bajas controladas.
8. **Uso operativo:** consultas de albaranes y servicios ya asignados, para informar el impacto de cambios.

**Controles comunes.** Barra guardar/cancelar/volver, guardia de cambios sin guardar, formularios de campos validados, desplegables con búsqueda, rejillas de líneas hijas, botones para alta/borrado por línea, confirmaciones, ventanas de selección y enlaces de mapa. Los controles de cada pestaña editan partes de una única obra antes de confirmar el guardado.

### Servicios recurrentes — `ServiciosRecurrentes` (`/modelos/servicios-recurrentes`)

**Grupos:** criterios de revisión, tabla de periodicidades activas y acciones de generación/navegación.

**Controles y operaciones.** Rejilla con periodicidad, obra y tarea; botón de sincronizar; enlaces a la pestaña de periodicidad de la obra y a la solicitud resultante. Informa las incidencias de sincronización.

### Clientes — `ClientesCrud` (`/modelos/clientes`)

**Grupos:** cabecera, buscador/filtros, listado paginado y navegación de ficha.

**Controles y operaciones.** Caja de búsqueda y rejilla de resultados Sage con paginación; botones de crear y editar. La edición usa código y ERP como clave, por lo que no se altera por error un cliente homónimo.

### Formulario de cliente — `ClientesEdit` (`/modelos/clientes/edit[/{Codigo}[/{Clienteerp}]]`)

**Pestañas o bloques funcionales:** datos identificativos/fiscales; condiciones comerciales (pago, moneda, IVA); dirección y población; contactos; direcciones de envío.

**Controles y operaciones.** Formularios con validación, selector/buscador de población, botón para alta de código postal, rejilla de contactos, rejilla de direcciones de envío y comandos de añadir/editar/eliminar cada línea. Incluye enlace a mapa de dirección y botones guardar/cancelar/volver respetando la URL de retorno.

### Estados de solicitud — `EstadosSolicitudCrud` (`/modelos/estados`)

**Grupos:** comprobación de permiso, catálogo y editor.

**Controles y operaciones.** Rejilla de estados, campos de descripción/orden/opciones de filtrado y botones CRUD. Si el usuario no está autorizado se bloquea el contenido y se ofrece vuelta a inicio.

### Poblaciones — `PoblacionesCrud` (`/modelos/poblaciones`)

**Dos modos.** En modo mantenimiento permite CRUD sobre códigos postales y municipios. En modo selector (parámetros `seleccionar` y `returnUrl`) incorpora acción **Seleccionar**, devuelve el valor al formulario de origen y evita salir del flujo.

**Controles.** Buscador, rejilla paginada, editores de código/localidad, comandos CRUD, botón de selección contextual y enlace de mapa.

### Plantas — `PlantasCrud` (`/modelos/plantas`)

**Grupos:** catálogo, datos de ubicación y operaciones de reasignación.

**Controles y operaciones.** Rejilla/formulario de planta, campos identificativos y coordenadas, selector de planta destino cuando debe reasignarse información, botones CRUD y enlace a mapa.

### Motivos de aplazamiento — `MotivosCrud` (`/modelos/motivos`)

Rejilla de catálogo y editor de motivo. Sus controles permiten alta, modificación y baja de las causas que aparecen en la anulación/aplazamiento de servicios.

### Camiones — `CamionesCrud` (`/modelos/camiones`)

Rejilla y formulario para identificación de vehículo. Incluye comandos CRUD y los campos de flota —incluida la tara cuando está configurada— que se reutilizan en operarios y pesajes.

### Zonas — `ZonasCrud` (`/modelos/zonas`)

Catálogo de zonas con rejilla, búsqueda/ruta, alta/edición/baja. La zona se usa para clasificar obras y determinar tarifas aplicables.

### Tarifas — `TarifasCrud` (`/modelos/tarifas`)

**Grupos:** cabecera; selección/consulta por zona; cabeceras de tarifa; líneas de artículo.

**Controles y operaciones.** Selector de zona, tablas de tarifas y precios por artículo Sage, editor de cabecera y detalle, altas/ediciones/bajas de líneas y confirmaciones. Los cambios se reflejan en obras y solicitudes que calculan precio.

### Obras clásico — `ObrasCrud` (`/modelos/obras`)

Mantenimiento alternativo de obras locales: rejilla con cliente/población y editor CRUD, creación de población auxiliar y enlace de ubicación. No es el acceso principal del menú, que dirige al mantenimiento ampliado `ObrasMnto`.

### Selector de obra — `ObrasSelector` (`/modelos/obras/selector`)

Tabla de obras con buscador global y acción de selección. Usa `returnUrl` validada para devolver `obraId` al solicitante; incorpora botón Volver seguro al origen o a Solicitudes.

## 3. Personal, usuarios y permisos

### Operarios — `OperariosCrud` (`/modelos/operarios`)

**Bloques:** ficha de operario; asignaciones de cargo/planta/camión; jornada y descanso; ausencias.

**Controles.** Rejilla de operarios, formulario de campos y listas de cargo, planta y camión; campos de horario; rejilla secundaria de ausencias con botones añadir, editar y borrar; comandos CRUD principales. Estas asignaciones alimentan los filtros y la planificación.

### Cargos — `CargosCrud` (`/modelos/cargos`)

Rejilla de puestos con formulario de descripción y comandos CRUD. El valor «Conductor» tiene efecto de interfaz al limitar el menú del usuario vinculado.

### Usuarios — `UsuariosCrud` (`/laboral/usuarios`, `/modelos/usuarios`)

**Bloques:** listado de usuarios, ficha de cuenta, vínculo operativo y contraseña.

**Controles.** Rejilla de usuarios, campos de identidad/correo, selectores de cliente y operario/técnico, botones alta/editar/eliminar, ventana o acción de cambio de contraseña y mensajes de validación. Los cambios afectan el acceso, no sustituyen los datos del operario.

## 4. Solicitudes, planificación y ejecución

### Solicitudes — `SolicitudesCrud` (`/modelos/solicitudes`)

**Grupos:** indicadores por estado, filtros, lista de solicitudes y accesos de planificación.

**Controles.** Tarjetas/contadores de estado, filtros de estado/tarea/operario, rejilla con datos de solicitud y botones **Nueva**, **Editar**, **Duplicar** y **Eliminar**; enlaces destacados a Programación y Planificación. Duplicar abre el editor en modo copia.

### Formulario de solicitud — `SolicitudesEdit` (`/modelos/solicitudes/edit[/{Id}]`)

**Pestañas o bloques funcionales:**

1. **Identificación:** número/estado, cliente, obra, tarea, prioridad y datos generales de la solicitud.
2. **Planificación:** fecha/hora, operario o conductor, planta, rutas, duración y cálculo de siguiente hueco. Incluye acciones para calcular o refrescar ruta.
3. **Ejecución/material:** contenedores, tipo, número de serie, artículos, cantidades/pesos y tarifa aplicada. Los controles se adaptan a la tarea seleccionada.
4. **Ubicación y observaciones:** dirección, coordenadas/mapa y textos operativos para el conductor.
5. **Control administrativo:** saldo de entrega de obra, OVP, albarán, DeCA/QR y relaciones con solicitudes reprogramadas.

**Controles.** Guardar/cancelar/volver y guardia de cambios; combos con búsqueda de cliente, obra, tarea, estado, operario, planta y tarifa; selector de fecha/hora; cuadros numéricos; casillas; tablas de contenedores/artículos; botones de añadir, editar y eliminar líneas; botones de cálculo de ruta/siguiente hueco; ventanas de confirmación, visor de documento/QR y enlaces de creación rápida de cliente u obra. La vista de albarán o DeCA se abre desde el recurso que devuelve la API.

### Planificación — `Planificacion` (`/servicios/planificacion`)

**Grupos:** filtros de estado/operario, área de planificación y detalle editable de solicitud.

**Controles.** Selectores de filtros, calendario/planificador o rejilla temporal de servicios, acciones de navegación a Solicitudes y Programación, y enlace de edición de un elemento planificado. La pantalla trabaja sobre la misma solicitud, no crea un registro de agenda independiente.

### Programación — `AsignacionSecuencialHorarios` (`/servicios/asignacion-secuencial`)

**Grupos:** criterios de lote, selección de solicitudes, propuesta de ruta/hueco y aplicación.

**Controles.** Filtros por estado/obra/tarea, lista multiselección de solicitudes, selector de conductor, fecha/hora, botón de obtener siguiente hueco, botón de calcular/forzar recalcular ruta y botones para asignar conductor o planificar en lote. Los mensajes informan cuántos servicios se actualizaron y los conflictos detectados.

### Tareas — `TareasCrud` (`/modelos/tareas`)

Rejilla y formulario de tipos de servicio. Los editores mantienen descripción y reglas de la tarea —por ejemplo, si crea albarán—; los comandos CRUD actualizan el catálogo que utiliza Solicitudes.

### Transiciones de tareas — `TareasRelacionesCrud` (`/modelos/tareas-relaciones`)

Rejilla de relaciones origen-destino, selectores de ambas tareas y comandos de alta/baja. Restringe las opciones que aparecen al reasignar una tarea en una solicitud.

### Asignación de tareas — `AsignacionTareas` (`/servicios/asignacion-tareas`)

**Grupos:** filtro/contexto de obra, solicitudes con contenedores, tarea destino y resultado.

**Controles.** Selectores de obra y tarea, rejilla de solicitudes/contenedores, selección de filas y botón de asignar. Sólo ofrece resultados compatibles con las transiciones definidas; los mensajes de proceso detallan errores o éxito.

### Mis servicios — `MisServicios` (`/servicios/mis-servicios`)

**Grupos:** filtros/estado personal, lista de servicios, acciones de ciclo de vida y documentos DeCA.

**Controles.** Rejilla o tarjetas adaptadas a móvil, datos de tarea/obra/fecha/estado, botones **Iniciar**, **Finalizar**, **Cancelar inicio**, **Cancelar finalización**, **Detalle** y **Firma**; acciones para emitir, descargar y mostrar QR DeCA. Las acciones se habilitan según el estado del servicio.

### Detalle de servicio — `MiServicioDetalle` (`/servicios/mis-servicios/{Id}`)

**Bloques:** obra/cliente; datos y planificación; observaciones; series; GPS; albaranes; anulación; OVP; DeCA; firma; fotos.

**Controles.** Etiquetas de solo lectura y campos operativos, selectores de motivo/estado cuando se permite cancelar, controles de geolocalización, enlaces/visor de documentos, panel de firma y galería/visor integrado de fotos. La carga de fotos usa una petición autenticada a `api/solicitudes/{id}/fotos/{idFoto}` y presenta el binario sin construir URL externa.

### Firma de solicitud — `Firma` (`/servicios/mis-servicios/{Id}/firma`)

**Bloques:** datos de cierre, series de contenedor, báscula, observaciones, firma y foto.

**Controles.** Editor `FirmaSolicitudEditor` (lienzo para dibujar, limpiar y confirmar firma), listas y tablas de series, campo de báscula/peso, área de texto de observaciones, selector de archivo y —en MAUI— botón de cámara, vista previa/visor integrado de imagen, botón guardar/enviar y volver. El adjunto se transmite autenticadamente al endpoint de fotos de la solicitud.

### Ubicación de camiones — `UbicacionCamionesWialon` (`/servicios/ubicacion-camiones`)

**Grupos:** cabecera, estado de integración y listado/mapa de posiciones.

**Controles.** Botón de actualizar ubicación, tabla o marcadores con vehículo/posición/fecha, enlace al portal Wialon cuando está configurado y mensajes de conexión. No modifica el maestro de camiones.

### Adjudicar kg a plantas — `AdjudicarKgPlantas` (`/servicios/adjudicar-kg-plantas`)

Pantalla de proceso: explicación/criterios, botón de ejecutar, indicador de progreso y panel de resultado (`ProcesoAdjudicarKgPlantas`) con totales, incidencias y mensajes. El proceso se delega a la API de albaranes de venta.

## 5. Documentos, correo e informes

### Albaranes de venta — `AlbaranesVentaCrud` (`/servicios/albaranes-venta`)

**Grupos:** cabecera/filtros, rejilla de albaranes, ficha de documento y líneas.

**Controles.** Selector de empresa, filtros, tabla de albaranes Sage, selección de cliente/obra/dirección de envío/forma de pago, tabla de artículos y líneas, totales y botones de consulta/actualización. Incluye datos de movimientos de entrega para mantener la trazabilidad de obra.

### Envío de albaranes — `AlbaranesCorreo` (`/servicios/albaranes-correo`)

**Grupos:** filtro pendientes/enviados, selección de documentos y resumen.

**Controles.** Conmutador/filtro por enviados, tabla con destinatario/documento/estado, selección de filas, botón **Enviar**, indicador de progreso y panel modal/en línea de resumen de envíos correctos y fallidos.

### Envío de facturas — `FacturasCorreo` (`/servicios/facturas-correo`)

Misma estructura que el envío de albaranes: filtro de estado, tabla seleccionable, acción Enviar, progreso y resumen. Añade consulta de ruta de origen para localizar el PDF de factura antes de enviarlo.

### Series de Sage — `SeriesSage50Crud` (`/servicios/series-sage50`)

**Grupos:** selector de empresa y listado de series/contadores.

**Controles.** Desplegable de empresa, rejilla de serie, número/contador y datos asociados; acciones de consulta y mantenimiento según los permisos que otorgue la API.

### Campos adicionales de albaranes — `CamposAdicionalesAlbaranes` (`/servicios/campos-adicionales-albaranes`)

Flujo legado protegido: primero valida el acceso; sólo después muestra los controles de proceso. Incluye botón de validar/procesar, indicador de ejecución y resultado. Está oculto del menú normal para evitar usar el proceso anterior por error.

### Precios especiales por obra — `PreciosEspecialesObraCrud` (`/servicios/precios-especiales-obra`)

Ruta heredada/de compatibilidad con botón de vuelta a Obras/Precios. La gestión funcional vigente de precios especiales se concentra en la pestaña correspondiente de `ObrasMntoEdit`.

### Informes — `Informes` (`/servicios/informes`)

**Grupos:** criterios, indicadores y resultado.

**Controles.** Filtros de estado, operario y rango de fechas; tarjetas de total, servicios de hoy, pendientes y finalizados; rejilla/listado de solicitudes obtenidas y botón de generar/obtener informe. El resultado se solicita a `api/solicitudes/informe`.

## 6. Parámetros y elementos no navegables

### Parámetros — `ParametrosCrud` (`/modelos/parametros`)

**Grupos:** autorización, parámetros de negocio, configuración documental e integración Sage.

**Controles.** Formulario de valores y rutas, selectores de estados/empresas/ejercicio, campos de credenciales/configuración, botones para recuperar instancia, seleccionar empresa y **Verificar conexión Sage**, guardar y volver. Si la autorización no es válida, no muestra el editor.

### Componentes visuales y de navegación

| Componente | Estructura y controles |
|---|---|
| `NavMenu` | Árbol `DxMenu` con grupos Maestros, Laboral, Servicios, Documentos, Informes y Configuración; enlaces de cada opción; cuenta/cerrar sesión y selector `DxComboBox` de tema. Evalúa el perfil de conductor antes de construir el árbol. |
| `Drawer` | Contenedor responsivo que muestra/oculta el menú lateral según tamaño de pantalla. |
| `MainLayout` | Marco de aplicación autenticada: cabecera, zona de navegación, contenido y acciones de cuenta. |
| `LoginLayout` | Marco simplificado para páginas de acceso sin menú operativo. |
| `UnsavedChangesGuard` | Intercepta navegación con formulario modificado y muestra confirmación de salir o permanecer. |
| `FirmaSolicitudEditor` | Lienzo JavaScript/Razor de firma: capturar trazos, limpiar, serializar y devolver la imagen de la firma al formulario. |
| `FilterRadioListPickerItem` | Selector reutilizable para representar listas de filtros mediante opciones de radio. |
| `RedirectToLogin` | Componente sin edición: redirige a Login al no existir identidad autenticada. |
| `Routes` / `App` | Registran el enrutador, los layouts y el punto de entrada de las páginas Razor. |
| `Error` (Web) | Pantalla técnica del host web para fallos no controlados; no forma parte del menú de negocio. |
