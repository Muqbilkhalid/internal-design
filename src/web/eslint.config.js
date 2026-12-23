import js from '@eslint/js';
import globals from 'globals';
import tseslint from 'typescript-eslint';
import reactHooks from 'eslint-plugin-react-hooks';

// Physical-direction Tailwind utilities are banned (design-system 6.1):
// use ms-/me-/ps-/pe-/start-/end-/text-start/text-end instead.
const physical =
  '(^|\\s)(-?(ml|mr|pl|pr|left|right)-\\S+|border-[lr](-\\S+)?|rounded-[lr](-\\S+)?|text-(left|right))(\\s|$)';

export default tseslint.config(
  { ignores: ['dist', 'node_modules', 'coverage', 'playwright-report', 'test-results'] },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  {
    files: ['**/*.{ts,tsx}'],
    languageOptions: { globals: globals.browser },
    plugins: { 'react-hooks': reactHooks },
    rules: {
      ...reactHooks.configs.recommended.rules,
      '@typescript-eslint/no-explicit-any': 'error',
      'no-restricted-syntax': [
        'error',
        {
          selector: `Literal[value=/${physical}/]`,
          message: 'Use logical utilities (ms-*, me-*, ps-*, pe-*, start-*, end-*, text-start/end).',
        },
      ],
    },
  },
  { files: ['*.config.{js,ts}', 'scripts/**/*.mjs', 'e2e/**/*.ts'], languageOptions: { globals: globals.node } },
  // Playwright fixtures call `use(...)`, which is not a React hook.
  { files: ['e2e/**/*.ts'], rules: { 'react-hooks/rules-of-hooks': 'off' } },
);
