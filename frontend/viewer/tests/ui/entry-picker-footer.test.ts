import {expect, test} from '@playwright/test';
import {DemoProjectPage} from './demo-project.page';

for (const viewport of [{width: 1100, height: 560}, {width: 390, height: 640}]) {
  test(`the word picker's footer covers the list from edge to edge at ${viewport.width}px`, async ({page}) => {
    const projectPage = new DemoProjectPage(page);
    await projectPage.goto();
    await page.setViewportSize(viewport);
    await page.getByRole('row').nth(2).click();
    await page.getByRole('button', {name: 'Link a component', exact: true}).click();

    const dialog = page.getByRole('dialog', {name: 'Link a component'});
    await dialog.getByRole('textbox').fill('a');
    const rows = dialog.getByRole('row');
    await expect(rows.nth(5)).toBeAttached();
    await rows.first().click();
    await expect(dialog.getByText('Word or meaning:')).toBeVisible();

    await expect
      .poll(() =>
        dialog.evaluate((el) => {
          const footerElement = el.querySelector('[data-slot=dialog-footer]')!;
          const footer = footerElement.getBoundingClientRect();
          const content = el.getBoundingClientRect();
          return {
            left: Math.round(footer.left - content.left - el.clientLeft),
            right: Math.round(content.left + el.clientLeft + el.clientWidth - footer.right),
            bottom: Math.round(content.top + el.clientTop + el.clientHeight - footer.bottom),
            seeThrough: getComputedStyle(footerElement).backgroundColor !== getComputedStyle(el).backgroundColor,
            scrollsSideways: el.scrollWidth > el.clientWidth,
          };
        }),
      )
      .toEqual({left: 0, right: 0, bottom: 0, seeThrough: false, scrollsSideways: false});
  });
}
