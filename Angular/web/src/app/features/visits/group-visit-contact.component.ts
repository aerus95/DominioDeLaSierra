import { HttpClient } from '@angular/common/http';
import { AfterViewInit, Component, ElementRef, HostListener, OnDestroy, inject, input, output, signal } from '@angular/core';
import { FormsModule, NgForm } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { environment } from '../../../environments/environment';
import { GROUP_MIN_PEOPLE, GroupVisitContact, groupVisitMessage, validGroupContact, validGroupPhone, whatsAppLink } from '../../core/group-visit-contact';
import { ModalFocusDirective } from '../../shared/modal-focus.directive';
import { NoticeDialogComponent } from '../../shared/notice-dialog.component';
import { SiteContactService } from '../../core/site-contact.service';

@Component({
  selector: 'ds-group-visit-contact',
  standalone: true,
  imports: [FormsModule, RouterLink, ModalFocusDirective, NoticeDialogComponent],
  template: `
    @if (!notice()) { <div class="group-overlay" (click)="close()">
      <section class="group-dialog" role="dialog" aria-modal="true" aria-labelledby="group-title" aria-describedby="group-description" dsModalFocus (click)="$event.stopPropagation()">
        <button type="button" class="group-close" (click)="close()" aria-label="Cerrar solicitud de grupo">×</button>
        <img class="group-signature" src="/assets/brand/dominio-emblem.svg" width="44" height="40" alt="">
        <p class="eyebrow">Grupos grandes · Más de 6 personas</p>
        <h2 id="group-title">Una visita pensada<br>para <em>vuestro grupo.</em></h2>
        <p id="group-description">Déjanos estos datos para hablar con la bodega y organizar la experiencia. La fecha, el precio y la disponibilidad se acuerdan personalmente.</p>
        <div class="group-context"><strong>{{ experience() }}</strong>@if (preferredDate()) { <span>Preferencia: {{ preferredDate() }} {{ preferredTime() }}</span> }</div>
        <form #groupForm="ngForm" (ngSubmit)="sendEmail(groupForm)">
          <div class="group-fields">
            <label for="group-name">Nombre de la persona de contacto
              <input id="group-name" name="name" [(ngModel)]="form.name" (ngModelChange)="invalidateDraft()" #nameField="ngModel" required maxlength="120" autocomplete="name" placeholder="Tu nombre y apellidos">
              @if (nameField.touched && !form.name.trim()) { <small class="group-error">Indica tu nombre.</small> }
            </label>
            <label for="group-email">Correo electrónico
              <input id="group-email" name="email" [(ngModel)]="form.email" (ngModelChange)="invalidateDraft()" #emailField="ngModel" type="email" email required maxlength="254" autocomplete="email" placeholder="tu@correo.com">
              @if (emailField.touched && emailField.invalid) { <small class="group-error">Introduce un correo válido.</small> }
            </label>
            <label for="group-phone">Número de teléfono
              <input id="group-phone" name="phone" [(ngModel)]="form.phone" (ngModelChange)="invalidateDraft()" #phoneField="ngModel" type="tel" required maxlength="40" autocomplete="tel" placeholder="+34 600 000 000" aria-describedby="group-phone-help">
              <small id="group-phone-help">Entre 7 y 15 dígitos; puedes incluir el prefijo y espacios.</small>
              @if (phoneField.touched && !phoneValid()) { <small class="group-error">Revisa el número de teléfono.</small> }
            </label>
            <label for="group-people">Personas aproximadas
              <input id="group-people" name="approximatePeople" [(ngModel)]="form.approximatePeople" (ngModelChange)="invalidateDraft()" #peopleField="ngModel" type="number" required [min]="minimumPeople" step="1" inputmode="numeric" placeholder="Por ejemplo, 12">
              @if (peopleField.touched && !peopleValid()) { <small class="group-error">Indica al menos 7 personas, sin decimales.</small> }
            </label>
          </div>
          <label class="privacy-check"><input type="checkbox" name="privacy" [(ngModel)]="form.privacy" (ngModelChange)="invalidateDraft()" required><span>Acepto la <a routerLink="/privacidad" (click)="close()">política de privacidad</a> y el tratamiento de mis datos para atender esta solicitud.</span></label>
          <div class="group-actions">
            <button type="button" class="button button-dark" [disabled]="sending() || groupForm.invalid || !valid()" (click)="sendEmail(groupForm)">{{ sending() ? 'Enviando…' : 'Enviar por correo' }}</button>
            <button type="button" class="button button-light" [disabled]="sending() || groupForm.invalid || !valid()" (click)="sendWhatsApp(groupForm)">Enviar por WhatsApp</button>
          </div>
          @if (whatsappNote()) { <p class="group-delivery" role="status">{{ whatsappNote() }}</p> }
          <input class="group-honeypot" name="website" [(ngModel)]="website" tabindex="-1" autocomplete="off" aria-hidden="true">
        </form>
      </section>
    </div> }
    @if (notice() === 'success') {
      <ds-notice-dialog title="Mensaje enviado correctamente" message="Hemos recibido tu solicitud. Muchas gracias por ponerte en contacto con nosotros. Nos pondremos en contacto contigo en un plazo de 24 a 48 horas." action="Aceptar" (closed)="closed.emit()" />
    }
    @if (notice() === 'error') {
      <ds-notice-dialog tone="error" title="No ha sido posible enviar tu mensaje" message="No ha sido posible enviar el correo. Inténtalo de nuevo más tarde o contacta con nosotros por teléfono." [detail]="site.details()?.phone ?? ''" action="Volver a intentarlo" (closed)="notice.set(null)" />
    }
  `,
  styles: [`
    .group-overlay{position:fixed;inset:0;z-index:1400;display:grid;place-items:center;padding:16px;background:#25131ac2;backdrop-filter:blur(7px)}
    .group-dialog{position:relative;width:min(620px,100%);max-height:calc(100dvh - 32px);overflow:auto;overscroll-behavior:contain;padding:32px;border:1px solid #d5c3aa;border-radius:22px;background:#faf7f0;color:#382029;box-shadow:0 24px 90px #190a1940}
    .group-close{position:absolute;top:14px;right:14px;display:grid;place-items:center;width:44px;height:44px;border:1px solid #dccdbb;border-radius:50%;background:transparent;color:#753047;font-size:26px;line-height:1}
    .group-close:hover{background:#eee5d9}.group-signature{display:block;object-fit:contain;margin:0 0 16px}
    .group-dialog>.eyebrow{font-size:.65rem;margin:0 44px 12px 0}.group-dialog h2{font-size:clamp(2rem,6vw,2.7rem);line-height:1.12;margin:0 0 14px}
    #group-description{font-size:.87rem;line-height:1.65;margin:0 0 18px;color:#6b5c62}
    .group-context{display:grid;gap:4px;margin-bottom:20px;padding:12px 16px;border-left:2px solid #b69a71;background:#eee6db;font-size:.8rem}.group-context span{color:#6b5c62}
    .group-fields{display:grid;grid-template-columns:1fr 1fr;gap:18px 16px}
    .group-fields label{display:grid;align-content:start;gap:7px;min-width:0;font:500 .78rem/1.4 'DM Sans',sans-serif}
    .group-fields input{box-sizing:border-box;min-width:0;width:100%;min-height:48px;padding:11px 12px;border:1px solid #cbbbaa;border-radius:9px;background:#fffcf7;color:#382029;font:400 16px/1.4 'DM Sans',sans-serif}
    .group-fields input:focus-visible{outline:2px solid #a77942;outline-offset:2px}.group-fields small{font-size:.7rem;font-weight:400;line-height:1.5;color:#76676d}.group-fields .group-error{color:#922e48}
    .group-dialog .privacy-check{margin:20px 0}.group-dialog .privacy-check input{min-width:18px;margin-top:2px}
    .group-dialog .button{box-sizing:border-box;justify-content:center;gap:14px;border-radius:9px}
    .group-actions{display:grid;grid-template-columns:1fr 1fr;gap:12px}
    .group-honeypot{position:absolute;left:-9999px;height:0;opacity:0}
    .group-ready{padding:14px 16px;margin-bottom:16px;border-radius:9px;background:#e9e1d4;font-size:.83rem;line-height:1.6}.group-ready p{margin:4px 0 0;overflow-wrap:anywhere}
    .group-delivery{margin:14px 0 0;font-size:.72rem;line-height:1.6;color:#76676d}.group-delivery a{text-decoration:underline;overflow-wrap:anywhere}
    @media(max-width:600px){.group-dialog{padding:24px 20px;border-radius:16px}.group-fields,.group-actions{grid-template-columns:1fr;gap:14px}.group-dialog h2{font-size:2rem}}
    @media(prefers-reduced-motion:reduce){.group-close,.group-dialog .button{transition:none}}
  `]
})
export class GroupVisitContactComponent implements AfterViewInit, OnDestroy {
  private readonly host = inject(ElementRef<HTMLElement>);
  ngAfterViewInit(): void { document.body.appendChild(this.host.nativeElement); }
  ngOnDestroy(): void { this.host.nativeElement.remove(); }
  readonly experience = input('Visita esencial');
  readonly preferredDate = input('');
  readonly preferredTime = input('');
  readonly closed = output<void>();
  readonly sending = signal(false);
  readonly whatsappNote = signal('');
  readonly notice = signal<'success' | 'error' | null>(null);
  readonly minimumPeople = GROUP_MIN_PEOPLE;
  readonly site = inject(SiteContactService);
  private readonly http = inject(HttpClient);
  form: GroupVisitContact = { name:'', email:'', phone:'', approximatePeople:null, privacy:false };
  website = '';
  valid(): boolean { return validGroupContact(this.form); }
  phoneValid(): boolean { return validGroupPhone(this.form.phone); }
  peopleValid(): boolean { return Number.isSafeInteger(this.form.approximatePeople) && Number(this.form.approximatePeople) >= this.minimumPeople; }
  invalidateDraft(): void { this.whatsappNote.set(''); }
  sendEmail(form: NgForm): void {
    if (this.sending() || form.invalid || !this.valid()) { form.control.markAllAsTouched(); return; }
    this.sending.set(true);
    this.whatsappNote.set('');
    this.http.post(`${environment.apiBaseUrl}/api/v1/inquiries/group-visit`, {
      name: this.form.name.trim(),
      email: this.form.email.trim(),
      phone: this.form.phone.trim(),
      approximatePeople: this.form.approximatePeople,
      experience: this.experience(),
      preferredDate: this.preferredDate(),
      preferredTime: this.preferredTime(),
      privacy: true,
      website: this.website
    }).subscribe({
      next: () => {
        this.sending.set(false);
        this.form = { name:'', email:'', phone:'', approximatePeople:null, privacy:false };
        this.website = '';
        form.resetForm();
        this.notice.set('success');
      },
      error: () => {
        this.sending.set(false);
        this.notice.set('error');
      }
    });
  }
  sendWhatsApp(form: NgForm): void {
    if (this.sending() || form.invalid || !this.valid()) { form.control.markAllAsTouched(); return; }
    const phone = this.site.details()?.whatsAppPhone ?? '';
    if (!phone) {
      this.whatsappNote.set('El teléfono de la bodega no está disponible. Puedes corregir los datos y volver a intentarlo.');
      return;
    }
    const url = whatsAppLink(phone, groupVisitMessage(this.form, {
      experience: this.experience(),
      preferredDate: this.preferredDate(),
      preferredTime: this.preferredTime()
    }));
    window.open(url, '_blank', 'noopener,noreferrer');
    this.whatsappNote.set('Se abrirá WhatsApp con el mensaje preparado. Revísalo y pulsa Enviar allí. Si necesitas corregir los datos, sigue en este formulario.');
  }
  @HostListener('document:keydown.escape') close(): void { if (!this.notice()) this.closed.emit(); }
}
