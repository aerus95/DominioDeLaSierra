import { AfterViewInit, Component, ElementRef, OnDestroy, inject, input, output } from '@angular/core';
import { ModalFocusDirective } from './modal-focus.directive';

@Component({
  selector: 'ds-notice-dialog',
  standalone: true,
  imports: [ModalFocusDirective],
  template: `
    <div class="notice-overlay" (click)="closed.emit()">
      <section class="notice-dialog" [class.plain]="tone() === 'success'" role="dialog" aria-modal="true" aria-labelledby="notice-title" dsModalFocus (click)="$event.stopPropagation()">
        @if (tone() === 'error') { <p class="notice-mark" aria-hidden="true">!</p> }
        <h2 id="notice-title">{{ title() }}</h2>
        <p>{{ message() }}</p>
        @if (detail()) { <p class="notice-detail">{{ detail() }}</p> }
        <button type="button" class="button button-dark" (click)="closed.emit()">{{ action() }}</button>
      </section>
    </div>
  `,
  styles: [`
    .notice-overlay { position:fixed; inset:0; z-index:1500; display:grid; place-items:center; padding:16px; background:#25131ac2; }
    .notice-dialog { width:min(460px,100%); max-height:calc(100dvh - 32px); overflow:auto; padding:32px 28px; border:1px solid #d5c3aa; border-radius:22px; background:#faf7f0; color:#382029; text-align:center; box-shadow:0 24px 90px #190a1940; }
    .notice-dialog.plain { padding:26px 28px 22px; }
    .notice-mark { width:52px; height:52px; margin:0 auto 14px; display:grid; place-items:center; border-radius:50%; background:#421f25; color:#f3e2c4; font:500 1.4rem/1 'Playfair Display',serif; }
    .notice-dialog h2 { margin:0 0 12px; font:500 clamp(1.7rem,4vw,2.2rem)/1.15 'Playfair Display',serif; color:#421f25; }
    .notice-dialog p { margin:0 0 18px; color:#5c4d52; line-height:1.6; }
    .notice-detail { font-weight:600; color:#421f25; }
    .notice-dialog .button { justify-content:center; min-width:160px; }
  `]
})
export class NoticeDialogComponent implements AfterViewInit, OnDestroy {
  private readonly host = inject(ElementRef<HTMLElement>);
  ngAfterViewInit(): void { document.body.appendChild(this.host.nativeElement); }
  ngOnDestroy(): void { this.host.nativeElement.remove(); }
  readonly title = input.required<string>();
  readonly message = input.required<string>();
  readonly detail = input('');
  readonly action = input('Cerrar');
  readonly tone = input<'success' | 'error'>('success');
  readonly closed = output<void>();
}
