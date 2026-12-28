//! Inline calculator. Behaviour mirrors the original .NET implementation,
//! including full-width input, `10%` vs `10 % 3`, implicit multiplication and
//! degree-based trigonometric functions.

pub fn try_evaluate(input: &str) -> Option<f64> {
    let text = normalize(input);
    if text.is_empty() || text.chars().count() > 256 || !looks_like_expression(&text) {
        return None;
    }
    let mut parser = Parser::new(&text);
    let result = parser.expression().ok()?;
    parser.skip_spaces();
    if !parser.at_end() || !result.is_finite() || result.abs() > 1e300 {
        return None;
    }
    Some(result)
}

pub fn format(value: f64) -> String {
    let mut rounded = (value * 1e10).round() / 1e10;
    if rounded == 0.0 {
        rounded = 0.0;
    }
    let abs = rounded.abs();
    if abs >= 1e15 || (abs > 0.0 && abs < 1e-9) {
        let raw = format!("{:e}", rounded);
        let (mantissa, exponent) = raw.split_once('e').unwrap_or((&raw, "0"));
        return format!(
            "{}E{}",
            mantissa,
            if exponent.starts_with('-') {
                exponent.to_string()
            } else {
                format!("+{}", exponent)
            }
        );
    }
    let fixed = format!("{:.*}", 10, abs);
    let trimmed = fixed.trim_end_matches('0').trim_end_matches('.');
    let (int_part, frac_part) = trimmed.split_once('.').unwrap_or((trimmed, ""));
    let mut grouped = String::new();
    let chars: Vec<char> = int_part.chars().collect();
    for (i, c) in chars.iter().enumerate() {
        if i > 0 && (chars.len() - i) % 3 == 0 {
            grouped.push(',');
        }
        grouped.push(*c);
    }
    if !frac_part.is_empty() {
        grouped.push('.');
        grouped.push_str(frac_part);
    }
    if rounded < 0.0 {
        format!("-{}", grouped)
    } else {
        grouped
    }
}

fn normalize(input: &str) -> String {
    let mut out = String::new();
    for c in input.chars() {
        if ('０'..='９').contains(&c) {
            out.push(char::from_u32('0' as u32 + (c as u32 - '０' as u32)).unwrap_or(c));
        } else if ('Ａ'..='Ｚ').contains(&c) {
            out.push(char::from_u32('A' as u32 + (c as u32 - 'Ａ' as u32)).unwrap_or(c));
        } else if ('ａ'..='ｚ').contains(&c) {
            out.push(char::from_u32('a' as u32 + (c as u32 - 'ａ' as u32)).unwrap_or(c));
        } else {
            out.push(match c {
                '×' | '✕' | '＊' => '*',
                '÷' | '／' => '/',
                '−' | '–' | '—' | '－' | '﹣' => '-',
                '＋' => '+',
                '（' => '(',
                '）' => ')',
                '＾' => '^',
                '％' => '%',
                '，' => ',',
                '．' => '.',
                '＝' | '=' => '=',
                '　' => ' ',
                other => other,
            });
        }
    }
    let mut text = out.trim().to_string();
    while text.ends_with('=') || text.ends_with(' ') {
        text.pop();
        text = text.trim_end().to_string();
    }
    remove_grouping(&text).replace("**", "^").trim().to_string()
}

fn remove_grouping(text: &str) -> String {
    if !text.contains(',') {
        return text.to_string();
    }
    let chars: Vec<char> = text.chars().collect();
    let mut out = String::new();
    for (i, &c) in chars.iter().enumerate() {
        if c == ',' {
            let previous_digit = out.chars().last().is_some_and(|x| x.is_ascii_digit());
            let mut digits = 0;
            let mut j = i + 1;
            while j < chars.len() && chars[j].is_ascii_digit() && digits < 4 {
                digits += 1;
                j += 1;
            }
            let three = digits == 3 && (j >= chars.len() || !chars[j].is_ascii_digit());
            if previous_digit && three {
                continue;
            }
        }
        out.push(c);
    }
    out
}

fn looks_like_expression(text: &str) -> bool {
    let (mut digit, mut operator, mut letter) = (false, false, false);
    for c in text.chars() {
        if c.is_ascii_digit() {
            digit = true;
        } else if matches!(c, '+' | '-' | '*' | '/' | '^' | '%' | '(' | ')') {
            operator = true;
        } else if c.is_alphabetic() || c == 'π' {
            letter = true;
        } else if c != ' ' && c != '.' && c != ',' {
            return false;
        }
    }
    if !digit {
        return letter && operator;
    }
    operator || letter
}

type CalcResult<T> = Result<T, ()>;

struct Parser {
    chars: Vec<char>,
    pos: usize,
}

impl Parser {
    fn new(text: &str) -> Self {
        Self {
            chars: text.chars().collect(),
            pos: 0,
        }
    }

    fn at_end(&self) -> bool {
        self.pos >= self.chars.len()
    }

    fn skip_spaces(&mut self) {
        while self.peek_raw() == Some(' ') {
            self.pos += 1;
        }
    }

    fn peek_raw(&self) -> Option<char> {
        self.chars.get(self.pos).copied()
    }

    fn peek(&mut self) -> Option<char> {
        self.skip_spaces();
        self.peek_raw()
    }

    fn take(&mut self, wanted: char) -> bool {
        self.skip_spaces();
        if self.peek_raw() == Some(wanted) {
            self.pos += 1;
            true
        } else {
            false
        }
    }

    fn take_word(&mut self, word: &str) -> bool {
        self.skip_spaces();
        let w: Vec<char> = word.chars().collect();
        if self.pos + w.len() > self.chars.len() {
            return false;
        }
        for (i, expected) in w.iter().enumerate() {
            if self.chars[self.pos + i].to_ascii_lowercase() != *expected {
                return false;
            }
        }
        self.pos += w.len();
        true
    }

    fn expression(&mut self) -> CalcResult<f64> {
        let mut value = self.term()?;
        loop {
            match self.peek() {
                Some('+') => {
                    self.pos += 1;
                    value += self.term()?;
                }
                Some('-') => {
                    self.pos += 1;
                    value -= self.term()?;
                }
                _ => break,
            }
        }
        Ok(value)
    }

    fn term(&mut self) -> CalcResult<f64> {
        let mut value = self.unary()?;
        loop {
            match self.peek() {
                Some('*') => {
                    self.pos += 1;
                    value *= self.unary()?;
                }
                Some('/') => {
                    self.pos += 1;
                    let divisor = self.unary()?;
                    if divisor == 0.0 {
                        return Err(());
                    }
                    value /= divisor;
                }
                Some('%') => {
                    self.pos += 1;
                    let next = self.peek();
                    if next.is_none()
                        || matches!(next, Some('+' | '-' | '*' | '/' | '^' | ')'))
                    {
                        value /= 100.0;
                    } else {
                        let divisor = self.unary()?;
                        if divisor == 0.0 {
                            return Err(());
                        }
                        value %= divisor;
                    }
                }
                Some('m') if self.take_word("mod") => {
                    let divisor = self.unary()?;
                    if divisor == 0.0 {
                        return Err(());
                    }
                    value %= divisor;
                }
                Some(c) if c == '(' || c == 'π' || c.is_alphabetic() => {
                    value *= self.unary()?;
                }
                _ => break,
            }
        }
        Ok(value)
    }

    fn unary(&mut self) -> CalcResult<f64> {
        match self.peek() {
            Some('+') => {
                self.pos += 1;
                self.unary()
            }
            Some('-') => {
                self.pos += 1;
                Ok(-self.unary()?)
            }
            _ => self.power(),
        }
    }

    fn power(&mut self) -> CalcResult<f64> {
        let value = self.primary()?;
        if self.peek() == Some('^') {
            self.pos += 1;
            return Ok(value.powf(self.unary()?));
        }
        Ok(value)
    }

    fn primary(&mut self) -> CalcResult<f64> {
        self.skip_spaces();
        let c = self.peek_raw().ok_or(())?;
        if c == '(' {
            self.pos += 1;
            let value = self.expression()?;
            if !self.take(')') {
                return Err(());
            }
            return Ok(value);
        }
        if c.is_ascii_digit() || c == '.' {
            return self.number();
        }
        if c == 'π' || c.is_alphabetic() {
            return self.identifier();
        }
        Err(())
    }

    fn number(&mut self) -> CalcResult<f64> {
        let start = self.pos;
        let mut dot = false;
        let mut digit = false;
        while let Some(c) = self.peek_raw() {
            if c.is_ascii_digit() {
                digit = true;
                self.pos += 1;
            } else if c == '.' && !dot {
                dot = true;
                self.pos += 1;
            } else {
                break;
            }
        }
        if !digit {
            return Err(());
        }
        let number: String = self.chars[start..self.pos].iter().collect();
        number.parse::<f64>().map_err(|_| ())
    }

    fn identifier(&mut self) -> CalcResult<f64> {
        let mut name = String::new();
        while let Some(c) = self.peek_raw() {
            if c == 'π' {
                name.push(c);
                self.pos += 1;
            } else if c.is_alphabetic() {
                name.extend(c.to_lowercase());
                self.pos += 1;
            } else {
                break;
            }
        }
        if name.is_empty() {
            return Err(());
        }
        if self.take('(') {
            let mut args = vec![self.expression()?];
            while self.take(',') {
                args.push(self.expression()?);
            }
            if !self.take(')') {
                return Err(());
            }
            return apply_function(&name, &args);
        }
        match name.as_str() {
            "pi" | "π" => Ok(std::f64::consts::PI),
            "e" => Ok(std::f64::consts::E),
            "tau" => Ok(std::f64::consts::TAU),
            _ => Err(()),
        }
    }
}

fn apply_function(name: &str, args: &[f64]) -> CalcResult<f64> {
    if name == "min" || name == "max" {
        let first = *args.first().ok_or(())?;
        return Ok(args.iter().skip(1).fold(first, |acc, value| {
            if name == "min" {
                acc.min(*value)
            } else {
                acc.max(*value)
            }
        }));
    }
    if name == "log" && args.len() == 2 {
        return Ok(args[0].log(args[1]));
    }
    if args.len() != 1 {
        return Err(());
    }
    let value = args[0];
    let deg = std::f64::consts::PI / 180.0;
    let result = match name {
        "abs" => value.abs(),
        "sqrt" => value.sqrt(),
        "cbrt" => value.cbrt(),
        "round" => value.round(),
        "floor" => value.floor(),
        "ceil" | "ceiling" => value.ceil(),
        "trunc" | "truncate" => value.trunc(),
        "sign" => {
            if value > 0.0 {
                1.0
            } else if value < 0.0 {
                -1.0
            } else {
                0.0
            }
        }
        "exp" => value.exp(),
        "ln" => value.ln(),
        "lg" | "log" => value.log10(),
        "log2" => value.log2(),
        "sin" => (value * deg).sin(),
        "cos" => (value * deg).cos(),
        "tan" => (value * deg).tan(),
        "asin" => value.asin() / deg,
        "acos" => value.acos() / deg,
        "atan" => value.atan() / deg,
        "sinh" => value.sinh(),
        "cosh" => value.cosh(),
        "tanh" => value.tanh(),
        _ => return Err(()),
    };
    if result.is_finite() {
        Ok(result)
    } else {
        Err(())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn ok(expr: &str, expected: f64) {
        let value = try_evaluate(expr).unwrap_or_else(|| panic!("expected {expr} to evaluate"));
        assert!((value - expected).abs() < 1e-9, "{expr}: got {value}, want {expected}");
    }

    fn bad(expr: &str) {
        assert!(try_evaluate(expr).is_none(), "expected {expr} to be rejected");
    }

    #[test]
    fn arithmetic_matches_original() {
        ok("2+2", 4.0);
        ok("2 + 3 * 4", 14.0);
        ok("(1+2)*3", 9.0);
        ok("2^10", 1024.0);
        ok("-2^2", -4.0);
        ok("2^-2", 0.25);
        ok("200*10%", 20.0);
        ok("10%3", 1.0);
        ok("10 mod 3", 1.0);
        ok("2(3+4)", 14.0);
        ok("2pi", std::f64::consts::PI * 2.0);
        ok("1,234+1", 1235.0);
        ok("2×3", 6.0);
        ok("10÷4", 2.5);
        ok("（1+2）×3", 9.0);
        ok("1+1=", 2.0);
        ok("0.1+0.2", 0.3);
    }

    #[test]
    fn functions_match_original() {
        ok("sqrt(16)", 4.0);
        ok("cbrt(-27)", -3.0);
        ok("sin(30)", 0.5);
        ok("cos(60)", 0.5);
        ok("log(1000)", 3.0);
        ok("ln(e)", 1.0);
        ok("abs(-7)", 7.0);
        ok("round(2.5)", 3.0);
        ok("min(3, 5)", 3.0);
        ok("max(3, 5, 9)", 9.0);
        ok("50%", 0.5);
        ok("2^0.5", 2.0_f64.sqrt());
    }

    #[test]
    fn invalid_and_bare_numbers_are_rejected() {
        for expr in ["2026", "2+", "1/0", "sqrt(-1)", "hello", r"C:\Windows", "1.5.2", ""] {
            bad(expr);
        }
    }

    #[test]
    fn formatting_is_human_readable() {
        assert_eq!(format(2.0), "2");
        assert_eq!(format(1234567.0), "1,234,567");
        assert_eq!(format(2.5), "2.5");
        assert!(format(1.0 / 3.0).starts_with("0.3333333333"));
        assert_eq!(format(-0.0), "0");
    }
}
