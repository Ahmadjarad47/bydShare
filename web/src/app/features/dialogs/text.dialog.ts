import { ChangeDetectionStrategy, Component } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

/** Closes with the typed text (or undefined when cancelled). */
@Component({
  selector: 'app-text-dialog',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MatDialogModule, MatButtonModule, MatFormFieldModule, MatInputModule],
  template: `
    <h2 mat-dialog-title>كتابة نص</h2>
    <mat-dialog-content>
      <mat-form-field class="full">
        <mat-label>اكتب هنا</mat-label>
        <textarea #box matInput rows="3" cdkFocusInitial></textarea>
        <mat-hint>يُضاف النص إلى الحقل المفتوح على الجوال</mat-hint>
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions>
      <button mat-button class="big" mat-dialog-close>إلغاء</button>
      <button mat-flat-button class="big" [mat-dialog-close]="box.value">إرسال</button>
    </mat-dialog-actions>
  `,
  styles: `.full { width: min(520px, 80vw); }`,
})
export class TextDialog {}
