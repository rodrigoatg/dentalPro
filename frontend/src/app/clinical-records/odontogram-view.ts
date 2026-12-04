import { CommonModule } from '@angular/common';
import { Component, EventEmitter, Input, Output } from '@angular/core';
import { DentalCondition, DentalConditionCode, DentalSurface, Odontogram } from '../core/clinical-records/clinical-record.models';

interface ConditionLegendItem { code: DentalConditionCode; label: string; }

@Component({
  selector: 'app-odontogram-view',
  imports: [CommonModule],
  templateUrl: './odontogram-view.html',
  styleUrl: './odontogram-view.css',
})
export class OdontogramView {
  @Input() odontogram: Odontogram | null = null;
  @Input() mode: 'readonly' | 'editing' = 'readonly';
  @Input() selectedTooth: number | null = null;
  @Input() selectedSurfaces: DentalSurface[] = [];
  @Output() selectedToothChange = new EventEmitter<number>();
  @Output() selectedSurfacesChange = new EventEmitter<DentalSurface[]>();

  protected readonly upperRight = [18, 17, 16, 15, 14, 13, 12, 11];
  protected readonly upperLeft = [21, 22, 23, 24, 25, 26, 27, 28];
  protected readonly lowerRight = [48, 47, 46, 45, 44, 43, 42, 41];
  protected readonly lowerLeft = [31, 32, 33, 34, 35, 36, 37, 38];

  protected readonly legend: ConditionLegendItem[] = [
    { code: 'Healthy', label: 'Sana' },
    { code: 'Caries', label: 'Caries' },
    { code: 'Restoration', label: 'Restauración' },
    { code: 'Crown', label: 'Corona' },
    { code: 'Fracture', label: 'Fractura' },
    { code: 'Missing', label: 'Ausente' },
    { code: 'Implant', label: 'Implante' },
    { code: 'Endodontics', label: 'Endodoncia' },
    { code: 'Sealant', label: 'Sellador' },
  ];

  protected conditionsFor(toothNumber: number): DentalCondition[] {
    return (this.odontogram?.conditions ?? []).filter(condition => condition.toothNumber === toothNumber);
  }

  protected activeSurfaceConditions(toothNumber: number): DentalCondition[] {
    return this.conditionsFor(toothNumber).filter(condition => condition.status === 'Active' && condition.surface !== null);
  }

  protected hasActiveGeneralCondition(toothNumber: number): boolean {
    return this.conditionsFor(toothNumber).some(condition => condition.status === 'Active' && condition.surface === null);
  }

  protected hasHealthyCondition(toothNumber: number): boolean {
    return this.conditionsFor(toothNumber).some(condition => condition.status === 'Active' && condition.code === 'Healthy');
  }

  protected statusLabel(toothNumber: number): string {
    const conditions = this.conditionsFor(toothNumber);
    if (conditions.length === 0) return 'Sin evaluar';
    if (this.hasHealthyCondition(toothNumber)) return 'Sana';
    if (conditions.some(condition => condition.status === 'Active')) return 'Con condiciones activas';
    return 'Sin condición activa';
  }

  protected conditionLabel(code: DentalConditionCode): string {
    return this.legend.find(item => item.code === code)?.label ?? 'Condición';
  }

  protected surfaceLabel(surface: DentalSurface): string {
    const labels: Record<DentalSurface, string> = {
      Mesial: 'Mesial', Distal: 'Distal', Vestibular: 'Vestibular',
      Palatina: 'Palatina', Lingual: 'Lingual', Incisal: 'Incisal', Oclusal: 'Oclusal',
    };
    return labels[surface];
  }

  protected surfaceAbbreviation(surface: DentalSurface): string {
    const abbreviations: Record<DentalSurface, string> = {
      Mesial: 'M', Distal: 'D', Vestibular: 'V', Palatina: 'P', Lingual: 'L', Incisal: 'I', Oclusal: 'O',
    };
    return abbreviations[surface];
  }

  protected placementClass(toothNumber: number, surface: DentalSurface): string {
    const quadrant = Math.floor(toothNumber / 10);
    const isMandibular = quadrant === 3 || quadrant === 4;
    if (surface === 'Vestibular') return isMandibular ? 'surface-bottom' : 'surface-top';
    if (surface === 'Palatina') return 'surface-bottom';
    if (surface === 'Lingual') return 'surface-top';
    if (surface === 'Incisal' || surface === 'Oclusal') return 'surface-center';
    const mesialOnRight = quadrant === 1 || quadrant === 4;
    const isMesial = surface === 'Mesial';
    return (isMesial === mesialOnRight) ? 'surface-right' : 'surface-left';
  }

  protected toneClass(code: DentalConditionCode): string { return `tone-${code.toLowerCase()}`; }

  protected selectTooth(toothNumber: number): void { this.selectedToothChange.emit(toothNumber); }

  protected availableSurfaces(toothNumber: number): DentalSurface[] {
    const quadrant = Math.floor(toothNumber / 10);
    const position = toothNumber % 10;
    const axial: DentalSurface[] = ['Mesial', 'Distal', 'Vestibular', quadrant <= 2 ? 'Palatina' : 'Lingual'];
    return [...axial, position <= 3 ? 'Incisal' : 'Oclusal'];
  }

  protected toggleSurface(surface: DentalSurface): void {
    const next = this.selectedSurfaces.includes(surface)
      ? this.selectedSurfaces.filter(item => item !== surface)
      : [...this.selectedSurfaces, surface];
    this.selectedSurfacesChange.emit(next);
  }

  protected isSurfaceSelected(surface: DentalSurface): boolean { return this.selectedSurfaces.includes(surface); }

  protected toothLabel(toothNumber: number): string {
    const conditions = this.conditionsFor(toothNumber);
    if (!conditions.length) return `Pieza ${toothNumber}, sin evaluar`;
    const summaries = conditions.map(condition => {
      const detail = condition.surface ? `, superficie ${this.surfaceLabel(condition.surface)}` : ', pieza completa';
      const status = condition.status === 'Active' ? 'activa' : 'resuelta';
      const notes = condition.notes?.trim() ? `, observación: ${condition.notes.trim()}` : '';
      return `${this.conditionLabel(condition.code)}${detail}, ${status}${notes}`;
    });
    return `Pieza ${toothNumber}: ${summaries.join('; ')}`;
  }
}
