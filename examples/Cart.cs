namespace LiveDemo {
    public static class Cart {
        public static decimal Total(decimal price, int quantity) {
            return price * quantity;
        }
        public static decimal Sample() {
            return Total(12.50m, 3);
        }
    }
}
