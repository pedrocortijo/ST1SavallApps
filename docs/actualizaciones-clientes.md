# Actualizaciones de clientes

La versión de la aplicación se define en `ST1Savall/ST1Savall/ST1Savall.csproj`. Para cada actualización, incremente `ApplicationDisplayVersion` (versión visible) y `ApplicationVersion` (entero interno de Android, necesariamente superior al de la instalación anterior). Mantenga el mismo `ApplicationId`.

## Firma de Android

Las publicaciones Release están configuradas para usar `C:\Users\usuario\AppData\Local\Xamarin\Mono for Android\debug.keystore`, con el alias `androiddebugkey`. En otros equipos, restaure la misma clave en la ubicación equivalente del perfil o indique `AndroidSigningKeyStore` al publicar. Si el archivo no existe, la firma debe fallar: no genere una clave nueva para actualizar instalaciones existentes.

Esta es una clave de depuración con contraseña predeterminada, por lo que debe guardarse una copia de seguridad protegida. Conservarla es imprescindible para actualizar instalaciones firmadas con ella. Antes de distribuir, compare el certificado del APK firmado con el de la versión instalada y pruebe la actualización en una tablet.

## Publicación en la red local o VPN

Para cada versión `x.x`, el APK se llamará `ST1Savall-x.x.apk` y el instalador de Windows `ST1Savall-x.x.exe`. La carpeta de destino se consulta en `InstallerDirectory` de la sección `Actualizaciones` del archivo de producción `E:\ST1Savall\appsettings.json`; actualmente es `H:\ST1Savall\Instaladores`. Antes de activar una versión, actualice los valores `InstallerFile` para que coincidan con los nombres reales publicados.

1. Publique la API y la nueva versión de los clientes. Esta primera versión con el control debe instalarse en cada equipo: las versiones anteriores no pueden recibir una obligación que todavía no conocen.
2. Cree en el servidor una carpeta para los instaladores y copie en ella el APK firmado y el instalador de Windows. Cada instalador debe probarse en su plataforma antes de ofrecerlo.
3. En la configuración de producción de la API añada, adaptando la ruta y los nombres:

```json
"Actualizaciones": {
  "InstallerDirectory": "H:\\ST1Savall\\Instaladores",
  "android": { "MinimumVersion": "1.0", "LatestVersion": "1.1", "InstallerFile": "ST1Savall-1.1.apk" },
  "windows": { "MinimumVersion": "1.0", "LatestVersion": "1.1", "InstallerFile": "ST1Savall-1.1.exe" }
}
```

La ruta debe ser local para el proceso de la API o una carpeta compartida accesible por su cuenta. Si se omite `InstallerDirectory`, se utiliza `instaladores` bajo la carpeta de la API. El nombre de cada archivo no debe contener rutas. Las versiones deben tener formato numérico como `1.0` o `1.1.0`; la mínima no puede ser mayor que la última. Con ambas versiones ausentes, el control queda desactivado para esa plataforma. Reinicie la API tras cambiar la configuración si el proveedor utilizado no recarga los cambios.

Los clientes consultan `api/actualizaciones/android` o `api/actualizaciones/windows` al arrancar. Si la versión instalada es inferior a la mínima, se bloquea el acceso y se ofrece la descarga desde el mismo servidor. El sistema operativo gestiona la instalación; en Android puede ser necesario autorizar la instalación desde el navegador. Para hacer obligatoria una versión ya disponible y probada, suba `MinimumVersion` a su número.

Si no se puede consultar la política, el cliente muestra un aviso y permite continuar y reintentar; por tanto, el bloqueo no se garantiza durante una caída de red. La descarga y la política son públicas dentro de la red accesible al servidor. HTTP no cifra ni protege su integridad: restrinja el acceso a la red local o VPN de confianza y proteja la carpeta de instaladores contra modificaciones no autorizadas. El APK debe estar firmado con la clave original; pruebe también la autenticidad y la instalación del paquete de Windows.
