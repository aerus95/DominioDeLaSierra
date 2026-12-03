import { HttpClient } from '@angular/common/http';
import { Component, inject, signal } from '@angular/core';
import { LocationMapComponent } from '../../shared/location-map.component';
import { FormsModule, NgForm } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { environment } from '../../../environments/environment';
import { NoticeDialogComponent } from '../../shared/notice-dialog.component';
import { QuietOption, QuietSelectComponent } from '../../shared/quiet-select.component';
import { SiteContactService } from '../../core/site-contact.service';

@Component({ selector: 'ds-contact', standalone: true, imports: [RouterLink, FormsModule, LocationMapComponent, NoticeDialogComponent, QuietSelectComponent], template: `
  <section class="contact-hero"><div class="contact-hero-image" aria-hidden="true"></div><div class="shell contact-hero-content"><p class="eyebrow light">Estamos al otro lado</p><h1>Cuéntanos<br><em>qué tienes en mente.</em></h1><p>Una visita, un pedido especial o una mesa que pide Rufete. Escríbenos y empezamos la conversación.</p></div><div class="contact-word" aria-hidden="true">HOLA</div></section>
  <section class="contact-form-wrap"><div class="contact-vine contact-vine-left" aria-hidden="true"></div><div class="contact-vine contact-vine-right" aria-hidden="true"></div><div class="contact-harvest" aria-hidden="true"></div><div class="shell contact-form-section section-pad"><div class="contact-form-copy"><p class="section-kicker">Escríbenos</p><h2>Una conversación<br>que empieza <em>aquí.</em></h2><p>Cuéntanos qué necesitas. El mensaje llega directamente a la bodega.</p><div class="contact-signature"><span>DS</span><p>Respondemos personalmente,<br>normalmente en menos de 48 horas.</p></div></div><form class="contact-form" (ngSubmit)="submitContact(contactForm)" #contactForm="ngForm"><div class="form-row"><label>Nombre y apellidos<input name="name" [(ngModel)]="form.name" autocomplete="name" required placeholder="Tu nombre"></label><label>Correo electrónico<input name="email" [(ngModel)]="form.email" type="email" autocomplete="email" required placeholder="tu@correo.com"></label></div><label>¿De qué hablamos?<ds-quiet-select name="topic" variant="field" [required]="true" [options]="topicOptions" [(ngModel)]="form.topic" /></label><label>Mensaje<textarea name="message" [(ngModel)]="form.message" rows="5" required placeholder="Cuéntanos un poco más..."></textarea></label><label class="privacy-check"><input type="checkbox" name="privacy" [(ngModel)]="form.privacy" required><span>Acepto la <a routerLink="/privacidad">política de privacidad</a>.</span></label><input class="contact-honeypot" name="website" [(ngModel)]="form.website" tabindex="-1" autocomplete="off" aria-hidden="true"><button type="submit" class="button button-dark" [disabled]="contactForm.invalid || sending()">{{ sending() ? 'Enviando…' : 'Enviar consulta' }} <span>↗</span></button></form></div></section>
  <section class="shell contact-channels"><div class="contact-intro"><p class="section-kicker">También estamos aquí</p><h2>Cerca, incluso<br>antes de <em>llegar.</em></h2><p>Somos una bodega pequeña. Cuando escribes o llamas, hablas directamente con nosotros.</p></div><div class="contact-channel-grid"><div class="contact-channel contact-channel-static"><span>01 · Correo</span><strong>{{ site.details()?.email }}</strong><small>Consultas, pedidos y restauración</small></div><div class="contact-channel contact-channel-static"><span>02 · Teléfono</span><strong>{{ site.details()?.phone }}</strong><small>De lunes a viernes · 10:00–18:00</small></div><a routerLink="/visitas" fragment="reservar" class="contact-channel contact-channel-accent"><span>03 · En persona</span><strong>Ven a la bodega</strong><i>↗</i><small>Reserva una experiencia en la Sierra</small></a></div></section>
  <section class="contact-map"><div class="contact-map-photo" aria-hidden="true"></div><div class="shell contact-location-layout"><div class="contact-location-copy"><span>40° 30' N · 5° 54' W</span><h2>San Esteban<br><em>de la Sierra</em></h2><p>Salamanca · España</p><a href="https://www.google.com/maps/search/?api=1&amp;query=Dominio+de+la+Sierra+San+Esteban+de+la+Sierra" target="_blank" rel="noopener" class="button button-light">Abrir en Google Maps <span>↗</span></a></div><ds-location-map class="contact-real-map" /></div></section>
    @if (notice() === 'success') {
      <ds-notice-dialog title="Mensaje enviado correctamente" message="Hemos recibido tu solicitud. Muchas gracias por ponerte en contacto con nosotros. Nos pondremos en contacto contigo en un plazo de 24 a 48 horas." action="Aceptar" (closed)="notice.set(null)" />
    }
    @if (notice() === 'error') {
      <ds-notice-dialog tone="error" title="No ha sido posible enviar tu mensaje" message="No ha sido posible enviar el correo. Inténtalo de nuevo más tarde o contacta con nosotros por teléfono." [detail]="site.details()?.phone ?? ''" action="Volver a intentarlo" (closed)="notice.set(null)" />
    }
`, styles: [`.contact-honeypot{position:absolute;left:-9999px;height:0;opacity:0}`] })
export class ContactComponent {
  readonly sending = signal(false);
  readonly notice = signal<'success' | 'error' | null>(null);
  readonly site = inject(SiteContactService);
  private readonly http = inject(HttpClient);
  readonly topicOptions: readonly QuietOption[] = [
    { value: 'visita', label: 'Organizar una visita' },
    { value: 'pedido', label: 'Pedido o tienda online' },
    { value: 'restauracion', label: 'Restauración y distribución' },
    { value: 'otro', label: 'Otra consulta' }
  ];
  form = { name: '', email: '', topic: '', message: '', privacy: false, website: '' };
  submitContact(form: NgForm): void {
    if (this.sending() || form.invalid) return;
    this.sending.set(true);
    this.http.post(`${environment.apiBaseUrl}/api/v1/inquiries/contact`, {
      name: this.form.name.trim(),
      email: this.form.email.trim(),
      topic: this.form.topic,
      message: this.form.message.trim(),
      privacy: true,
      website: this.form.website
    }).subscribe({
      next: () => {
        this.sending.set(false);
        this.form = { name: '', email: '', topic: '', message: '', privacy: false, website: '' };
        form.resetForm();
        this.notice.set('success');
      },
      error: () => {
        this.sending.set(false);
        this.notice.set('error');
      }
    });
  }
}
