import { expect, Page, test } from '@playwright/test';

async function loginAs(page: Page, email: string) {
  await page.goto('/login');
  await page.getByLabel('Perfil de demonstração').selectOption(email);
  await expect(page.getByLabel('Senha')).not.toHaveValue('');
  await page.getByRole('button', { name: 'Continuar' }).click();
  await page.getByRole('button', { name: 'Preencher' }).click();
  await page.getByRole('button', { name: 'Entrar' }).click();
  await expect(page.getByRole('heading', { name: 'Painel gerencial' })).toBeVisible();
}

test('login com senha + MFA leva ao painel com indicadores', async ({ page }) => {
  await loginAs(page, 'gestor@demo.hub');
  await expect(page.getByText('Empreendimentos', { exact: true }).first()).toBeVisible();
  await expect(page.locator('.kpi .v').first()).toHaveText(/\d+/);
});

test('rule-checking aponta coeficiente de aproveitamento acima do limite', async ({ page }) => {
  await loginAs(page, 'analista@vilanova.demo');
  await page.getByRole('link', { name: 'Empreendimentos' }).click();
  await page.getByRole('row', { name: /Jardins do Pequi/ }).first().click();
  await page.getByRole('tab', { name: /Documentos/ }).click();
  await expect(page.getByText(/Coeficiente de aproveitamento 2,70 excede o máximo/)).toBeVisible();
});

test('perfil de incorporadora não vê integrações nem auditoria', async ({ page }) => {
  await loginAs(page, 'incorporadora@cerrado.demo');
  await expect(page.getByRole('link', { name: 'Integrações e API' })).toHaveCount(0);
  await expect(page.getByRole('link', { name: 'Auditoria e LGPD' })).toHaveCount(0);
});

test('rota protegida sem sessão redireciona ao login', async ({ page }) => {
  await page.goto('/auditoria');
  await expect(page).toHaveURL(/\/login/);
});
