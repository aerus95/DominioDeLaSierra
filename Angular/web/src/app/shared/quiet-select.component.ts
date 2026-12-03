import { Component, computed, forwardRef, input, signal } from '@angular/core';
import { ControlValueAccessor, NG_VALIDATORS, NG_VALUE_ACCESSOR, ValidationErrors, Validator } from '@angular/forms';
import { DismissOutsideDirective } from './dismiss-outside.directive';

export interface QuietOption {
  value: string;
  label: string;
}

@Component({
  selector: 'ds-quiet-select',
  standalone: true,
  imports: [DismissOutsideDirective],
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => QuietSelectComponent), multi: true },
    { provide: NG_VALIDATORS, useExisting: forwardRef(() => QuietSelectComponent), multi: true }
  ],
  template: `
    <div class="quiet-select" [class.field]="variant() === 'field'" [class.invalid]="showInvalid()" [class.open]="open()" dsDismissOutside (dsDismissOutside)="open.set(false)">
      <button type="button" class="quiet-trigger" [disabled]="disabled()" aria-haspopup="listbox" [attr.aria-expanded]="open()" [attr.aria-label]="ariaLabel() || null" (click)="toggle()" (keydown)="onKey($event)" (blur)="markTouched()">
        <span [class.placeholder]="!selectedLabel()">{{ selectedLabel() || placeholder() }}</span>
        <svg viewBox="0 0 12 8" aria-hidden="true"><path d="M1 1.5 6 6.5 11 1.5" fill="none" stroke="currentColor" stroke-width="1.2" stroke-linecap="round" stroke-linejoin="round"/></svg>
      </button>
      @if (open()) {
        <ul class="quiet-menu" role="listbox" [attr.aria-label]="ariaLabel() || null">
          @for (option of options(); track option.value; let index = $index) {
            <li role="presentation">
              <button type="button" role="option" [attr.aria-selected]="option.value === value()" [class.chosen]="option.value === value()" [class.active]="index === highlight()" (mouseenter)="highlight.set(index)" (click)="choose(option.value)">{{ option.label }}</button>
            </li>
          }
        </ul>
      }
    </div>
  `,
  styles: [`
    .quiet-select { position: relative; display: inline-block; min-width: 5.5rem; color: var(--ink); font-family: 'DM Sans', sans-serif; }
    .quiet-select.field { display: block; width: 100%; text-transform: none; letter-spacing: 0; font-size: 1rem; }
    .quiet-trigger { width: 100%; min-height: 36px; display: flex; align-items: center; justify-content: space-between; gap: .7rem; padding: 0 .7rem; border: 1px solid #ddd3c6; border-radius: 8px; background: #fffdf9; color: var(--ink); font: 400 .84rem/1 'DM Sans', sans-serif; }
    .field .quiet-trigger { min-height: 46px; padding: 0 .85rem; font-size: .95rem; }
    .quiet-trigger span { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .quiet-trigger .placeholder { color: var(--muted); }
    .quiet-trigger svg { width: 10px; height: 7px; flex: 0 0 auto; color: var(--wine); }
    .quiet-trigger:hover { border-color: #c9b69a; }
    .quiet-trigger:focus-visible { outline: 2px solid var(--gold); outline-offset: 2px; }
    .quiet-trigger:disabled { opacity: .45; cursor: not-allowed; }
    .quiet-select.invalid .quiet-trigger { border-color: #8b2e35; }
    .quiet-menu { position: absolute; z-index: 8; top: calc(100% + 4px); left: 0; right: 0; min-width: 100%; margin: 0; padding: .25rem; list-style: none; border: 1px solid #ddd3c6; border-radius: 8px; background: #fffdf9; }
    .quiet-menu button { width: 100%; min-height: 34px; padding: 0 .6rem; border: 0; border-radius: 6px; background: transparent; color: var(--ink); text-align: left; font: 400 .84rem/1 'DM Sans', sans-serif; }
    .field .quiet-menu button { min-height: 40px; font-size: .95rem; }
    .quiet-menu button:hover, .quiet-menu button.active { background: #f3ece3; color: var(--wine); }
    .quiet-menu button.chosen { color: var(--wine); font-weight: 600; }
    .quiet-menu button:focus-visible { outline: 2px solid var(--gold); outline-offset: -2px; }
  `]
})
export class QuietSelectComponent implements ControlValueAccessor, Validator {
  readonly options = input.required<readonly QuietOption[]>();
  readonly placeholder = input('Selecciona una opción');
  readonly ariaLabel = input('');
  readonly variant = input<'compact' | 'field'>('compact');
  readonly required = input(false);
  readonly open = signal(false);
  readonly highlight = signal(-1);
  readonly value = signal('');
  readonly disabled = signal(false);
  private readonly touched = signal(false);
  readonly selectedLabel = computed(() => this.options().find((option) => option.value === this.value())?.label ?? '');
  readonly showInvalid = computed(() => this.required() && this.touched() && this.value().length === 0);
  private onChange: (value: string) => void = () => undefined;
  private onTouched: () => void = () => undefined;
  markTouched(): void { this.touched.set(true); this.onTouched(); }

  writeValue(value: string | null): void { this.value.set(value ?? ''); }
  registerOnChange(fn: (value: string) => void): void { this.onChange = fn; }
  registerOnTouched(fn: () => void): void { this.onTouched = fn; }
  setDisabledState(disabled: boolean): void { this.disabled.set(disabled); }
  validate(): ValidationErrors | null {
    return this.required() && this.value().length === 0 ? { required: true } : null;
  }

  toggle(): void {
    if (this.disabled()) return;
    this.open.update((open) => !open);
    if (this.open()) this.highlight.set(this.selectedIndex());
  }

  choose(value: string): void {
    this.value.set(value);
    this.onChange(value);
    this.touched.set(true);
    this.onTouched();
    this.open.set(false);
  }

  onKey(event: KeyboardEvent): void {
    if (this.disabled()) return;
    const options = this.options();
    if (event.key === 'Escape') { this.open.set(false); return; }
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      if (!this.open()) { this.open.set(true); this.highlight.set(this.selectedIndex()); return; }
      const delta = event.key === 'ArrowDown' ? 1 : -1;
      const current = this.highlight() < 0 ? (delta > 0 ? -1 : 0) : this.highlight();
      this.highlight.set((current + delta + options.length) % options.length);
      return;
    }
    if (event.key === 'Home' || event.key === 'End') {
      if (!this.open()) return;
      event.preventDefault();
      this.highlight.set(event.key === 'Home' ? 0 : options.length - 1);
      return;
    }
    if (event.key !== 'Enter' && event.key !== ' ') return;
    event.preventDefault();
    if (!this.open()) { this.open.set(true); this.highlight.set(this.selectedIndex()); return; }
    const option = options[this.highlight()];
    if (option) this.choose(option.value);
  }

  private selectedIndex(): number {
    const index = this.options().findIndex((option) => option.value === this.value());
    return index;
  }
}
