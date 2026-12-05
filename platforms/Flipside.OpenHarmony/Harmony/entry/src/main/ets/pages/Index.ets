import { common } from '@kit.AbilityKit';
import { window } from '@kit.ArkUI';
import { WindNativeSession, WindSession } from '../wind/WindSession';

@Entry
@Component
struct Index {
    private session: WindSession | undefined;
    private surface: WindNativeSession | undefined;
    private active: boolean = true;
    private readonly activeChanged = (active: boolean): void => {
        this.active = active;
        this.session?.setActive(active);
    };

    private context(): common.UIAbilityContext {
        return this.getUIContext().getHostContext() as common.UIAbilityContext;
    }

    aboutToAppear(): void {
        this.context().eventHub.on('windActive', this.activeChanged);
    }

    aboutToDisappear(): void {
        this.context().eventHub.off('windActive', this.activeChanged);
        this.releaseSurface();
    }

    onPageShow(): void {
        this.activeChanged(true);
    }

    onPageHide(): void {
        this.activeChanged(false);
    }

    private releaseSurface(): void {
        if (this.session) this.session.dispose();
        else this.surface?.dispose();
        this.session = undefined;
        this.surface = undefined;
    }

    private connect(surface: WindNativeSession): void {
        this.releaseSurface();
        this.surface = surface;
        const context = this.context();
        window.getLastWindow(context)
            .then((mainWindow: window.Window): void => {
                if (this.surface !== surface) return;
                this.session = new WindSession(
                    surface,
                    mainWindow,
                    context.filesDir,
                    context.resourceDir,
                    550,
                    400,
                    (_enabled: boolean): void => {},
                    (): void => { context.terminateSelf(); },
                    (message: string): void => { console.error(message); },
                    context.cacheDir
                );
                this.session.setActive(this.active);
            })
            .catch((error: Error): void => {
                if (this.surface === surface) this.releaseSurface();
                console.error(error.message);
            });
    }

    build() {
        Stack() {
            XComponent({ id: 'WindSurface', type: XComponentType.SURFACE, libraryname: 'entry' })
                .width('100%')
                .height('100%')
                .focusable(true)
                .defaultFocus(true)
                .onLoad((exports: Object): void => { this.connect(exports as WindNativeSession); })
                .onDestroy((): void => { this.releaseSurface(); })
        }
        .width('100%')
        .height('100%')
    }
}
