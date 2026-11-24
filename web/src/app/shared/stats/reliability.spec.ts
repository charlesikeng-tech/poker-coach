import { reliability } from './reliability';

describe('reliability', () => {
  it('returns none for 0 opportunities', () => {
    expect(reliability(0)).toBe('none');
  });

  it('returns low for under 10 opportunities', () => {
    expect(reliability(1)).toBe('low');
    expect(reliability(5)).toBe('low');
    expect(reliability(9)).toBe('low');
  });

  it('returns medium for 10–29 opportunities', () => {
    expect(reliability(10)).toBe('medium');
    expect(reliability(20)).toBe('medium');
    expect(reliability(29)).toBe('medium');
  });

  it('returns high for 30+ opportunities', () => {
    expect(reliability(30)).toBe('high');
    expect(reliability(100)).toBe('high');
    expect(reliability(1000)).toBe('high');
  });
});
