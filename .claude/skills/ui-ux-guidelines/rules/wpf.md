# Windows — WPF (.NET 8)

Todo esto vive en `desktop/src/app` (presentation). Los ViewModels dependen de la capa `application`
por interfaz; la vista no llama a adaptadores. Sin contenedor de DI. **.NET 8 no tiene `ThemeMode`/tema
Fluent** (es de .NET 9+): el aspecto lo damos nosotros con `ResourceDictionary` y estilos.

## Accesibilidad (CRÍTICO)

### a11y-contrast — contraste mínimo
Texto normal ≥ 4,5:1 (grande ≥ 3:1); bordes y estados que significan algo ≥ 3:1.
- Do: texto secundario claro sobre el fondo oscuro del tema, verificado con una herramienta de contraste.
- Don't: gris medio sobre gris oscuro; texto de 11 px de color atenuado (mínimo 12 px y buen contraste).

### a11y-labels — nombre accesible para lectores de pantalla
```xml
<Button Content="Iniciar transmisión" AutomationProperties.HelpText="Empieza a enviar el audio del PC al teléfono"/>
<Button AutomationProperties.Name="Copiar IP"><Path Data="{StaticResource CopyIcon}"/></Button>
<TextBlock Text="{Binding StatusText}" AutomationProperties.LiveSetting="Polite"/>
```
- Do: `AutomationProperties.Name` en controles solo-icono; `LiveSetting="Polite"` en el texto de estado; `LabeledBy` para asociar etiqueta y campo.
- Don't: `TextBlock` con `MouseDown` como falso botón (usar `Button`); `Image` suelta sin nombre.

### a11y-not-color-only — el color no es el único aviso
- Do: estado = color + icono + texto ("Conectado: 1 teléfono").
- Don't: barra o punto de color sin texto.

### a11y-keyboard — todo se hace con teclado
- Do: orden de Tab = orden visual (`TabIndex`/orden del XAML); `IsDefault="True"` en la acción primaria, `IsCancel` en cancelar; teclas de acceso (`Content="_Iniciar"`); atajos con `Window.InputBindings`; foco **visible** en todos los controles.
- Don't: `Focusable="False"` en controles interactivos; quitar `FocusVisualStyle` sin sustituirlo; lógica solo en `MouseDown`.
```xml
<Style x:Key="FocusRing"><Setter Property="Control.Template"><Setter.Value>
  <ControlTemplate><Rectangle Stroke="{StaticResource FocusBrush}" StrokeThickness="2" RadiusX="6" RadiusY="6"/></ControlTemplate>
</Setter.Value></Setter></Style>
```

### a11y-high-contrast — respetar el modo de alto contraste de Windows
- Do: si `SystemParameters.HighContrast` es `true`, usar `SystemColors.*BrushKey` en el diccionario de tema.
- Don't: fijar colores que desaparecen en alto contraste.

### a11y-text-scale — tamaños y texto
- Do: tamaños en el sistema tipográfico del tema (ver `type-roles`); contenedores que crecen (`MinHeight`, `TextWrapping="Wrap"`).
- Don't: alto fijo sobre texto; recortar mensajes de error.

## Interacción (CRÍTICO)

### touch-target / touch-spacing — tamaño de los objetivos
- Do: botones con `MinHeight="36"` (ratón) y `MinWidth="36"`; si el equipo puede ser táctil, 44 px; separar controles ≥ 8 px.
- Don't: iconos de 16 px tocables sin `Padding`; botón destructivo pegado al primario.

### state-feedback — estados visuales completos
El `Button` por defecto (Aero2) ignora `Background` en hover/pulsado y se ve mal en un tema oscuro:
defina un `ControlTemplate` con `Trigger`s para `IsMouseOver`, `IsPressed`, `IsKeyboardFocused` e `IsEnabled`.
```xml
<ControlTemplate.Triggers>
  <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentHoverBrush}"/></Trigger>
  <Trigger Property="IsPressed" Value="True"><Setter TargetName="Bd" Property="Background" Value="{StaticResource AccentPressedBrush}"/></Trigger>
  <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Bd" Property="Opacity" Value="0.45"/></Trigger>
</ControlTemplate.Triggers>
```
- Don't: `Background="#F29D35"` en cada botón: se pierde hover/pulsado y el foco.

### state-disabled — desactivado con motivo
- Do: `ICommand.CanExecute` (no `IsEnabled` manual) y un texto cercano que diga por qué ("Detén la transmisión para cambiar el puerto").
- Don't: botón gris sin explicación.

### state-loading — esperas
- Do: mientras arranca la captura, `ProgressBar IsIndeterminate` + texto, y la acción primaria desactivada; nunca congelar la ventana (`async`/`await`).
- Don't: trabajo largo en el hilo de UI; `Dispatcher.Invoke` desde audio/red (usar `BeginInvoke`).

## Layout (ALTO)

### layout-scale — rejilla de 4/8 px en recursos
```xml
<Thickness x:Key="SpaceS">8</Thickness>
<Thickness x:Key="SpaceM">16</Thickness>
<Thickness x:Key="SpaceL">24</Thickness>
```
- Do: `Margin="{StaticResource SpaceM}"`, `CornerRadius` y tamaños de una escala corta.
- Don't: `Margin="13,7,0,9"`: valores sueltos.

### layout-no-fixed-size / layout-adaptive — la ventana se puede redimensionar
- Do: `Grid` con `*` y `Auto`; `MinWidth`/`MinHeight` en la ventana; `ScrollViewer` si el contenido puede no caber; ancho máximo del contenido (`MaxWidth`) centrado en pantallas grandes.
- Don't: `Width="350"` en el área principal; `Canvas` con posiciones absolutas; `Margin` enorme para alinear.

### dpi-aware — nítido en cualquier escala de pantalla
- Do: manifiesto `app.manifest` con `PerMonitorV2`; iconos vectoriales (`Path`, `DrawingImage`); `UseLayoutRounding="True"` en la ventana.
- Don't: `Image` PNG de 32×32 para iconos; coordenadas en píxeles físicos.

## Tipografía y color (MEDIO)

### type-roles — escala tipográfica en recursos
- Do: estilos con nombre (`TitleText`, `BodyText`, `CaptionText`) con una escala corta (12/14/16/20/28); fuente del sistema (`Segoe UI Variable` en Windows 11, con *fallback* a `Segoe UI`).
- Don't: `FontSize="17"` suelto; más de 4–5 tamaños por ventana. Una fuente de marca nueva es una **decisión**: se pregunta.

### color-tokens — pinceles con nombre, no hex en la vista
```xml
<!-- App.xaml: ResourceDictionary mergeado con Themes/Dark.xaml -->
<SolidColorBrush x:Key="SurfaceBrush" Color="#1B2130"/>
<SolidColorBrush x:Key="TextSecondaryBrush" Color="#AAB2C5"/>
<!-- Vista -->
<Border Background="{DynamicResource SurfaceBrush}"/>
```
- Do: pinceles semánticos (`SurfaceBrush`, `TextPrimaryBrush`, `AccentBrush`, `ErrorBrush`); `DynamicResource` solo si el tema cambia en ejecución, `StaticResource` si no.
- Don't: `Background="#1B2130"` en cada elemento.
- Añadir `Themes/Light.xaml` y seguir el tema del sistema (`AppsUseLightTheme` en el registro) es una **decisión**: se pregunta.

### color-dark — oscuro y claro verificados por separado
- Do: comprobar el contraste de cada par texto/fondo en ambos temas si existen ambos.
- Don't: dar por probado el segundo tema solo porque el primero cumple.

### icon-vector — iconos coherentes
- Do: `Path`/`DrawingImage` en recursos; si se usa la fuente `Segoe Fluent Icons`, tener *fallback* `Segoe MDL2 Assets` (Windows 10).
- Don't: emojis como iconos de la UI.

## Movimiento (MEDIO)

### motion-purpose / motion-nonblocking
- Do: `Storyboard` cortos (150–250 ms) que expliquen un cambio (aparecer un aviso, barra de nivel suave).
- Don't: animaciones en bucle decorativas; bloquear la interacción durante una transición.

### motion-reduced — respetar "mostrar animaciones en Windows"
```csharp
// Con animaciones desactivadas en Windows, los cambios de estado son inmediatos.
bool animate = SystemParameters.ClientAreaAnimation;
```

## Estructura de la UI (MEDIO)

### ui-mvvm — vista delgada, ViewModel con estado
- Do: `INotifyPropertyChanged` escrito a mano (una base pequeña en `app`); `ICommand` con una `RelayCommand` mínima propia; `Binding` en lugar de asignar `Text` en código; code-behind solo para lógica de vista (foco, ventana). Hoy `MainWindow.xaml.cs` aún tiene lógica (diferido a Fase 5, `docs/architecture.md`).
- Don't: lógica de transmisión en `Click`; `async void` fuera de manejadores de evento.
- `CommunityToolkit.Mvvm` (`[ObservableProperty]`, `[RelayCommand]`): **requiere preguntar: dependencia nueva**.

### ui-state-model — un estado de UI explícito
- Do: el ViewModel expone un estado con nombre (`Idle`, `Starting`, `Transmitting`, `Error`) y el XAML usa `DataTrigger` por estado.
- Don't: varios `bool` (`IsBusy`, `IsError`, `IsOn`) combinables a estados imposibles.

### ui-text-es — texto en español, claro
- Do: textos en XAML o en el ViewModel, en español, sin jerga ("No se encontró una red Wi-Fi"); identificadores en inglés.
- Don't: mostrar `ex.Message` crudo al usuario; archivos `.resx` hasta que haya un segundo idioma (se pregunta).

## Excluido a propósito
Tema Fluent (`ThemeMode`, .NET 9+), contenedor de DI/Generic Host, mensajería entre ViewModels y
bibliotecas de UI de terceros: no encajan con `docs/architecture.md` o son dependencias nuevas.
