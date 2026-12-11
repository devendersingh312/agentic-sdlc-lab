import { randomUUID } from 'node:crypto';
import { expect, test } from '@playwright/test';

test('new and duplicate submissions offer the same sign-in prompt', async ({ page }) => {
  const email = `registration-${randomUUID()}@example.invalid`;
  for (const address of [email, ` ${email.toUpperCase()} `]) {
    await page.goto('/register');
    await page.getByLabel('Name').fill('DocFlow Tester');
    await page.getByLabel('Email').fill(address);
    await page.getByLabel('Password', { exact: true }).fill(`sample ${randomUUID()}`);
    await page.getByRole('button', { name: 'Register' }).click();
    await expect(page.getByRole('status')).toHaveText('You can continue to sign in.');
    await expect(page.getByRole('link', { name: 'Sign in' })).toHaveAttribute('href', '/sign-in');
  }
  await page.getByRole('link', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/sign-in$/);
});

test('shows rules and field errors and accepts pasted passwords', async ({ page }) => {
  await page.goto('/register');
  const name = page.getByLabel('Name');
  const email = page.getByLabel('Email');
  const password = page.getByLabel('Password', { exact: true });
  await expect(page.getByText(/15 to 128 characters/)).toBeVisible();
  await expect(name).toHaveAttribute('autocomplete', 'name');
  await expect(email).toHaveAttribute('autocomplete', 'email');
  await expect(password).toHaveAttribute('autocomplete', 'new-password');

  await page.getByRole('button', { name: 'Register' }).click();
  await expect(name).toHaveAttribute('aria-invalid', 'true');
  await expect(email).toHaveAttribute('aria-invalid', 'true');
  await expect(password).toHaveAttribute('aria-invalid', 'true');
  await expect(password).toHaveAccessibleDescription(/15 to 128 characters/);

  const pasted = ` pasted ${randomUUID()} `;
  await name.fill(pasted);
  await name.selectText();
  await name.press('ControlOrMeta+c');
  await password.focus();
  await password.press('ControlOrMeta+v');
  await expect(password).toHaveValue(pasted);
  await name.fill('DocFlow Tester');
  await email.fill(`paste-${randomUUID()}@example.invalid`);
  await page.getByRole('button', { name: 'Register' }).click();
  await expect(page.getByRole('status')).toHaveText('You can continue to sign in.');
});
