/** Contact requests, not bookings or availability guarantees. */
export const GROUP_CONTACT_EMAIL = 'info@dominiodelasierra.com';
export const GROUP_MIN_PEOPLE = 7;

export interface GroupVisitContact {
  name: string;
  email: string;
  phone: string;
  approximatePeople: number | null;
  privacy: boolean;
}
export interface GroupVisitContext {
  experience: string;
  preferredDate?: string;
  preferredTime?: string;
}
export function validGroupPhone(phone: string): boolean {
  const digits = phone.replace(/\D/g, '');
  return /^\+?[\d\s().-]+$/.test(phone.trim()) && digits.length >= 7 && digits.length <= 15;
}
export function validGroupContact(value: GroupVisitContact): boolean {
  return value.name.trim().length > 0 && value.name.trim().length <= 120
    && value.email.trim().length <= 254 && /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.email.trim())
    && value.phone.length <= 40 && validGroupPhone(value.phone)
    && Number.isSafeInteger(value.approximatePeople) && Number(value.approximatePeople) >= GROUP_MIN_PEOPLE
    && value.privacy === true;
}
export function groupVisitMessage(value: GroupVisitContact, context: GroupVisitContext): string {
  return [
    'Buenos días:',
    '',
    'Me gustaría solicitar información y disponibilidad para realizar una visita a la bodega Dominio de la Sierra con un grupo de más de seis personas.',
    '',
    'A continuación, facilito los datos de la solicitud:',
    '',
    'Nombre: ' + value.name.trim(),
    'Correo electrónico: ' + value.email.trim(),
    'Teléfono: ' + value.phone.trim(),
    'Número de personas: ' + value.approximatePeople,
    'Experiencia seleccionada: ' + context.experience,
    ...(context.preferredDate ? ['Fecha preferida: ' + context.preferredDate] : []),
    ...(context.preferredTime ? ['Hora orientativa: ' + context.preferredTime] : []),
    '',
    'Quedo pendiente de vuestra respuesta para confirmar la disponibilidad y organizar la visita.',
    '',
    'Muchas gracias.',
    '',
    'Un saludo,',
    value.name.trim()
  ].join('\n');
}

export function whatsAppLink(phone: string, message: string): string {
  const digits = phone.replace(/\D/g, '');
  return 'https://wa.me/' + digits + '?text=' + encodeURIComponent(message);
}
