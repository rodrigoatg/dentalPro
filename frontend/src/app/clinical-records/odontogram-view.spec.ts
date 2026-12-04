import { ComponentFixture, TestBed } from '@angular/core/testing';
import { vi } from 'vitest';
import { DentalCondition, Odontogram } from '../core/clinical-records/clinical-record.models';
import { OdontogramView } from './odontogram-view';

describe('OdontogramView', () => {
  let fixture: ComponentFixture<OdontogramView>;

  const condition = (overrides: Partial<DentalCondition>): DentalCondition => ({
    id: 'condition-1', toothNumber: 16, code: 'Caries', surface: null, notes: null, status: 'Active',
    createdAt: '2044-03-10T12:00:00Z', originClinicalEntryId: 'entry-1', resolvedAt: null,
    resolvedClinicalEntryId: null, ...overrides,
  });

  const render = (conditions: DentalCondition[] = []) => {
    fixture = TestBed.createComponent(OdontogramView);
    fixture.componentInstance.odontogram = { id: 'odontogram-1', conditions } satisfies Odontogram;
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  };

  beforeEach(() => TestBed.configureTestingModule({ imports: [OdontogramView] }).compileComponents());

  it('renders the 32 permanent FDI teeth in the expected upper and lower quadrants', () => {
    const element = render();
    const teeth = Array.from(element.querySelectorAll<HTMLElement>('[data-tooth]'));
    expect(teeth).toHaveLength(32);
    expect(new Set(teeth.map(tooth => Number(tooth.dataset['tooth']))).size).toBe(32);
    expect(element.querySelector('[aria-label="Cuadrante superior derecho"]')?.textContent)
      .toContain('18');
    const upperRight = element.querySelector('[aria-label="Cuadrante superior derecho"]')!;
    expect(Array.from(upperRight.querySelectorAll('[data-tooth]')).map(tooth => tooth.getAttribute('data-tooth')))
      .toEqual(['18', '17', '16', '15', '14', '13', '12', '11']);
    expect(Array.from(element.querySelectorAll('[aria-label="Cuadrante inferior izquierdo"] [data-tooth]'))
      .map(tooth => tooth.getAttribute('data-tooth'))).toEqual(['31', '32', '33', '34', '35', '36', '37', '38']);
    expect(element.textContent).toContain('Maxilar superior');
    expect(element.textContent).toContain('Mandíbula');
  });

  it('distinguishes unevaluated teeth from a Healthy condition', () => {
    const element = render([condition({ code: 'Healthy', toothNumber: 11 })]);
    const unevaluated = element.querySelector<HTMLElement>('[data-tooth="12"]')!;
    const healthy = element.querySelector<HTMLElement>('[data-tooth="11"]')!;
    expect(unevaluated.getAttribute('aria-label')).toContain('sin evaluar');
    expect(unevaluated.querySelector('.tooth-status')?.textContent).toContain('Sin evaluar');
    expect(healthy.getAttribute('aria-label')).toContain('Sana');
    expect(healthy.querySelector('.tooth-shape')?.classList.contains('is-healthy')).toBe(true);
  });

  it('shows whole-tooth conditions separately from localized surface markers', () => {
    const element = render([
      condition({ id: 'general', code: 'Crown', toothNumber: 16, surface: null }),
      condition({ id: 'localized-mesial', code: 'Caries', toothNumber: 17, surface: 'Mesial' }),
      condition({ id: 'localized-vestibular', code: 'Fracture', toothNumber: 17, surface: 'Vestibular' }),
      condition({ id: 'lower-lingual', code: 'Sealant', toothNumber: 47, surface: 'Lingual' }),
      condition({ id: 'lower-vestibular', code: 'Caries', toothNumber: 47, surface: 'Vestibular' }),
      condition({ id: 'resolved', code: 'Sealant', toothNumber: 27, surface: 'Oclusal', status: 'Resolved' }),
    ]);
    const general = element.querySelector<HTMLElement>('[data-tooth="16"]')!;
    const localized = element.querySelector<HTMLElement>('[data-tooth="17"]')!;
    const resolved = element.querySelector<HTMLElement>('[data-tooth="27"]')!;
    expect(general.querySelector('.tooth-shape')?.classList.contains('has-general-condition')).toBe(true);
    expect(general.textContent).toContain('Pieza completa');
    expect(localized.querySelector('.surface-right')?.textContent).toBe('M');
    expect(localized.querySelector('.surface-top')?.textContent).toBe('V');
    expect(localized.getAttribute('aria-label')).toContain('superficie Mesial');
    const lower = element.querySelector<HTMLElement>('[data-tooth="47"]')!;
    expect(lower.querySelector('.surface-top')?.textContent).toBe('L');
    expect(lower.querySelector('.surface-bottom')?.textContent).toBe('V');
    expect(resolved.textContent).toContain('Resuelta');
    expect(resolved.querySelector('.condition-chip')?.classList.contains('is-resolved')).toBe(true);
    expect(resolved.querySelector('.tooth-shape')?.classList.contains('has-resolved')).toBe(true);
  });

  it('provides text labels for every catalog condition and focusable horizontal scrolling', () => {
    const element = render();
    expect(element.querySelectorAll('.legend li')).toHaveLength(9);
    expect(element.querySelector('.odontogram-scroll')?.getAttribute('tabindex')).toBe('0');
    expect(element.querySelector('[data-tooth="18"]')?.getAttribute('aria-label')).toContain('Pieza 18');
  });

  it('renders an empty, unevaluated chart when the API has no odontogram', () => {
    fixture = TestBed.createComponent(OdontogramView);
    fixture.componentInstance.odontogram = null;
    fixture.detectChanges();
    expect(fixture.nativeElement.querySelectorAll('[data-tooth]')).toHaveLength(32);
    expect(fixture.nativeElement.querySelector('[data-tooth="18"]')?.textContent).toContain('Sin evaluar');
  });

  it('defaults to readonly and exposes no interactive tooth controls', () => {
    const element = render();
    expect(fixture.componentInstance.mode).toBe('readonly');
    expect(element.querySelector('.tooth-select')).toBeNull();
    expect(element.querySelector('.surface-picker')).toBeNull();
  });

  it('allows tooth and anatomically compatible surface selection in editing mode', () => {
    fixture = TestBed.createComponent(OdontogramView);
    fixture.componentInstance.odontogram = { id: 'odontogram-1', conditions: [] };
    fixture.componentInstance.mode = 'editing';
    fixture.componentInstance.selectedTooth = 16;
    const toothSelected = vi.spyOn(fixture.componentInstance.selectedToothChange, 'emit');
    const surfacesChanged = vi.spyOn(fixture.componentInstance.selectedSurfacesChange, 'emit');
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    const toothButton = element.querySelector<HTMLButtonElement>('[data-tooth="16"] .tooth-select')!;
    toothButton.click();
    expect(toothSelected).toHaveBeenCalledWith(16);
    expect(element.querySelectorAll('[data-tooth="16"] .surface-picker button')).toHaveLength(5);
    expect(element.querySelector('[data-tooth="16"] .surface-picker')?.textContent).toContain('Palatina');
    expect(element.querySelector('[data-tooth="16"] .surface-picker')?.textContent).toContain('Oclusal');
    element.querySelector<HTMLButtonElement>('[data-tooth="16"] .surface-picker button')!.click();
    expect(surfacesChanged).toHaveBeenCalledWith(['Mesial']);

    fixture.componentInstance.selectedTooth = 31;
    fixture.detectChanges();
    const lowerPicker = element.querySelector('[data-tooth="31"] .surface-picker')!;
    expect(lowerPicker.textContent).toContain('Lingual');
    expect(lowerPicker.textContent).toContain('Incisal');
    expect(lowerPicker.textContent).not.toContain('Palatina');
    expect(lowerPicker.textContent).not.toContain('Oclusal');
  });
});
