import MarkdownIt from 'markdown-it';

const markdown = new MarkdownIt({ html: false, linkify: true });

interface Options {
  baseUrl: string;
  fragmentBase?: string;
  minimumHeading?: number;
}

export function renderProjectMarkdown(source: string, { baseUrl, fragmentBase, minimumHeading }: Options) {
  const env = {};
  const tokens = markdown.parse(source, env);
  const firstLevel = Math.min(...tokens
    .filter((token) => token.type === 'heading_open')
    .map((token) => Number(token.tag[1])));

  for (const token of tokens) {
    if (minimumHeading && (token.type === 'heading_open' || token.type === 'heading_close')) {
      const level = Math.min(6, Number(token.tag[1]) - firstLevel + minimumHeading);
      token.tag = `h${level}`;
    }

    for (const child of token.children ?? []) {
      // Preserve the description and avoid loading images from a third-party host.
      if (child.type === 'image') {
        child.type = 'text';
        continue;
      }
      if (child.type !== 'link_open') continue;
      const href = child.attrGet('href');
      if (!href || /^[a-z][a-z\d+.-]*:/i.test(href)) continue;
      const url = URL.parse(href, href.startsWith('#') ? fragmentBase ?? baseUrl : baseUrl);
      if (url) child.attrSet('href', url.href);
    }
  }

  return markdown.renderer.render(tokens, markdown.options, env);
}
