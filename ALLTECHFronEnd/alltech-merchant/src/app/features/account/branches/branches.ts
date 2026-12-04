import { Component } from '@angular/core';
import { FormsModule } from '@angular/forms';

interface Branch { name: string; city: string; address: string; status: string; }

@Component({
  selector: 'app-branches',
  imports: [FormsModule],
  templateUrl: './branches.html',
  styles: []
})
export class Branches {
  protected branchName = '';
  protected branchCity = '';
  protected added = false;

  readonly branches: Branch[] = [
    { name: 'Head Office', city: 'Addis Ababa', address: 'Bole Road', status: 'ACTIVE' },
    { name: 'Bole Branch', city: 'Addis Ababa', address: 'Bole Medhanealem', status: 'ACTIVE' },
    { name: 'Hawassa Branch', city: 'Hawassa', address: 'Fikir Hiwot Street', status: 'PENDING' }
  ];

  addBranch(): void {
    this.added = true;
    this.branches.push({ name: this.branchName, city: this.branchCity, address: 'To be confirmed', status: 'PENDING' });
    this.branchName = '';
    this.branchCity = '';
  }
}